using System;
using System.IO;
using NAudio.Wave;

namespace SystemAudioRecorder
{
    // WASAPI delivers interleaved samples. Construct the speaker matrix once per take.
    internal sealed class AudioMixer
    {
        private readonly int channels, stride, sampleBytes, outputBytes;
        private readonly bool floating, mono, dither;
        private readonly double[] left, right;
        private readonly Random noise = new Random();
        public readonly WaveFormat Output;
        public float PeakLeft, PeakRight;
        public long ClippedFrames;

        public static int Layout(WaveFormat format)
        {
            var extended = format as WaveFormatExtensible;
            if (extended == null) return 0;
            // NAudio serializes the fmt chunk size (4 bytes), WAVEFORMATEX (18),
            // valid bits (2), then dwChannelMask. Never infer it from private fields.
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                extended.Serialize(writer);
                return BitConverter.ToInt32(stream.ToArray(), 24);
            }
        }

        public AudioMixer(WaveFormat format, int mask, int bits, bool dualMono)
        {
            channels = format.Channels;
            stride = format.BlockAlign;
            sampleBytes = format.BitsPerSample / 8;
            var ext = format as WaveFormatExtensible;
            floating = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                (ext != null && ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));
            bool pcm = format.Encoding == WaveFormatEncoding.Pcm ||
                (ext != null && ext.SubFormat == new Guid("00000001-0000-0010-8000-00aa00389b71"));
            if (channels < 1 || channels > 32 || stride != channels * sampleBytes ||
                format.SampleRate < 8000 || format.SampleRate > 768000 ||
                !(floating && format.BitsPerSample == 32 || pcm &&
                  (format.BitsPerSample == 16 || format.BitsPerSample == 24 || format.BitsPerSample == 32)))
                throw new NotSupportedException("设备格式不受支持，请选择 PCM 或浮点输出设备。");
            if (bits != 16 && bits != 24) throw new ArgumentOutOfRangeException("bits");
            Output = new WaveFormat(format.SampleRate, bits, 2);
            outputBytes = bits / 8;
            mono = dualMono;
            dither = floating || format.BitsPerSample > bits || mono || channels > 2;
            left = new double[channels];
            right = new double[channels];
            if (channels == 1) { left[0] = right[0] = 1; return; }
            if (channels == 2) { left[0] = right[1] = 1; return; }
            if (mask == 0) mask = Layout(format);
            int count = 0;
            for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) count++;
            // Common fallback layouts when the driver does not report speaker positions.
            if (count != channels)
            {
                switch (channels)
                {
                    case 3: mask = 7; break;
                    case 4: mask = 0x33; break;
                    case 5: mask = 0x37; break;
                    case 6: mask = 0x3f; break;
                    case 7: mask = 0x70f; break;
                    case 8: mask = 0x63f; break;
                    case 12: mask = 0x2d63f; break;
                    default: mask = -1; break;
                }
            }
            int index = 0;
            double sumL = 0, sumR = 0;
            for (int bit = 0; bit < 32 && index < channels; bit++)
            {
                int speaker = 1 << bit;
                if ((mask & speaker) == 0) continue;
                const double side = 0.7071067811865476;
                switch (speaker)
                {
                    case 1: left[index] = 1; break;
                    case 2: right[index] = 1; break;
                    case 4: left[index] = right[index] = side; break;
                    case 8: left[index] = right[index] = 0.25; break;
                    case 16: case 64: case 512: case 4096: case 32768: left[index] = side; break;
                    case 32: case 128: case 1024: case 16384: case 131072: right[index] = side; break;
                    default: left[index] = right[index] = 0.5; break;
                }
                sumL += left[index]; sumR += right[index++];
            }
            // Fixed headroom avoids clipping coincident peaks and avoids pumping.
            // Leave one quantization step so rounding at full scale cannot trip the overload indicator.
            double fullScale = bits == 24 ? 8388608.0 : 32768.0;
            double scale = Math.Max(1, Math.Max(sumL, sumR)) * fullScale / (fullScale - 1);
            for (int i = 0; i < channels; i++) { left[i] /= scale; right[i] /= scale; }
        }

        private double Sample(byte[] source, int offset)
        {
            if (floating)
            {
                float v = BitConverter.ToSingle(source, offset);
                return float.IsNaN(v) || float.IsInfinity(v) ? 0 : v;
            }
            if (sampleBytes == 2) return BitConverter.ToInt16(source, offset) / 32768.0;
            if (sampleBytes == 3)
            {
                int v = source[offset] | source[offset+1] << 8 | (sbyte)source[offset+2] << 16;
                return v / 8388608.0;
            }
            return BitConverter.ToInt32(source, offset) / 2147483648.0;
        }

        private int Quantize(double sample)
        {
            int scale = outputBytes == 2 ? 32768 : 8388608;
            double v = sample * scale;
            if (dither && sample != 0) v += noise.NextDouble() - noise.NextDouble();
            return (int)Math.Round(Math.Max(-scale, Math.Min(scale - 1, v)));
        }

        private void Put(byte[] target, int offset, int value)
        {
            target[offset] = (byte)value;
            target[offset + 1] = (byte)(value >> 8);
            if (outputBytes == 3) target[offset + 2] = (byte)(value >> 16);
        }

        public int Frames(int bytes)
        {
            if (bytes < 0 || bytes % stride != 0) throw new InvalidDataException("设备返回了不完整的音频帧。");
            return bytes / stride;
        }

        public int ConvertBlock(byte[] input, int length, ref byte[] target)
        {
            if (length > input.Length) throw new ArgumentOutOfRangeException("length");
            int required = checked(Frames(length) * Output.BlockAlign);
            if (target == null || target.Length < required) target = new byte[required];
            double peakL = 0, peakR = 0;
            int dst = 0;
            for (int offset = 0; offset < length; offset += stride)
            {
                double l = 0, r = 0;
                for (int ch = 0; ch < channels; ch++)
                {
                    double v = Sample(input, offset + ch * sampleBytes);
                    l += v * left[ch]; r += v * right[ch];
                }
                if (mono) r = l = (l + r) * 0.5;
                peakL = Math.Max(peakL, Math.Abs(l));
                peakR = Math.Max(peakR, Math.Abs(r));
                if (Math.Abs(l) > 1 || Math.Abs(r) > 1) ClippedFrames++;
                int a = Quantize(l);
                Put(target, dst, a);
                Put(target, dst + outputBytes, mono ? a : Quantize(r));
                dst += Output.BlockAlign;
            }
            PeakLeft = (float)peakL;
            PeakRight = (float)peakR;
            return required;
        }
    }
}

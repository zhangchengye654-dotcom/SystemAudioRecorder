using System;
using System.IO;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace SystemAudioRecorder
{
    internal enum Format { Mp3, Wave24, Wave16, Both }

    internal sealed class Result
    {
        public string Path, Warning;
        public long Frames, Clipped;
        public int Rate;
        public bool Saved { get { return !String.IsNullOrEmpty(Path); } }
    }

    // Publish by renaming within the same directory. Never replace an existing user file.
    internal sealed class Output
    {
        public readonly string Temp, Wave, Mp3;
        private readonly string encoding;
        private readonly Format format;
        private readonly int bitrate;
        internal Output(string directory, Format kind, int kbps)
        {
            if (String.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory) ||
                Path.GetPathRoot(directory).Length < 3)
                throw new ArgumentException("请选择完整的录音保存路径。");
            directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(directory);
            string id = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" +
                Guid.NewGuid().ToString("N").Substring(0, 6);
            string stem = Path.Combine(directory, "系统录音_" + id);
            if (stem.Length > 235) throw new PathTooLongException("保存路径过长，请选择较短的目录。");
            Temp = stem + ".partial.wav";
            Wave = stem + ".wav";
            Mp3 = stem + ".mp3";
            encoding = stem + ".encoding.mp3";
            format = kind;
            bitrate = kbps;
        }

        public static int Mp3Rate(int input)
        {
            return input == 32000 || input == 44100 || input == 48000 ? input : 48000;
        }

        private static void Encode(string input, string target, int kbps)
        {
            MediaFoundationApi.Startup();
            try
            {
                using (var source = new WaveFileReader(input))
                {
                    int rate = Mp3Rate(source.WaveFormat.SampleRate);
                    if (rate == source.WaveFormat.SampleRate)
                        MediaFoundationEncoder.EncodeToMp3(source, target, kbps * 1000);
                    else
                    {
                        using (var resampler = new MediaFoundationResampler(source, new WaveFormat(rate, 16, 2)))
                        {
                            resampler.ResamplerQuality = 60;
                            MediaFoundationEncoder.EncodeToMp3(resampler, target, kbps * 1000);
                        }
                    }
                    // Reject undecodable or materially truncated output before discarding PCM.
                    using (var check = new MediaFoundationReader(target))
                    {
                        if (check.WaveFormat.Channels != 2 || check.WaveFormat.SampleRate != rate ||
                            check.Read(new byte[4096], 0, 4096) == 0 ||
                            check.TotalTime.TotalSeconds + 0.3 < source.TotalTime.TotalSeconds)
                            throw new InvalidDataException("生成的 MP3 未通过完整性检查。");
                    }
                }
            }
            finally { MediaFoundationApi.Shutdown(); }
        }

        public Result Finish(long frames, int rate, long clipped, Exception error,
            Action<string, string, int> encoder = null)
        {
            var result = new Result { Frames = frames, Rate = rate, Clipped = clipped };
            if (frames == 0)
            {
                result.Warning = error == null ? "未收到音频，请播放声音并确认输出设备。" : error.Message;
                // A write fault could leave valid bytes despite an incomplete header.
                if (File.Exists(Temp) && new FileInfo(Temp).Length <= 46)
                    try { File.Delete(Temp); } catch (IOException) { }
                return result;
            }
            result.Path = Temp;
            try
            {
                using (var reader = new WaveFileReader(Temp))
                {
                    if (reader.Length != frames * reader.WaveFormat.BlockAlign)
                        throw new InvalidDataException("WAV 长度与录制帧数不符。");
                }
                File.Move(Temp, Wave);
                result.Path = Wave;
            }
            catch (Exception ex)
            {
                result.Warning = "录音未完整封存，请检查临时 WAV。" + ex.Message;
                if (!File.Exists(Temp)) result.Path = null;
                return result;
            }
            if (error != null)
            {
                result.Warning = "录音中断，已保留 WAV。" + error.Message;
                return result;
            }
            if (format != Format.Mp3 && format != Format.Both) return result;
            try
            {
                if (encoder == null) Encode(Wave, encoding, bitrate);
                else encoder(Wave, encoding, bitrate);
                File.Move(encoding, Mp3);
            }
            catch (Exception ex)
            {
                try { File.Delete(encoding); } catch (Exception) { }
                result.Warning = "MP3 导出失败，已保留 WAV。" + ex.Message;
                return result;
            }
            result.Path = Mp3;
            if (format == Format.Mp3)
            {
                try { File.Delete(Wave); }
                catch (Exception) { result.Warning = "MP3 已保存，原始 WAV 也保留在同一目录。"; }
            }
            return result;
        }
    }
}

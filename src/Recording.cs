using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace SystemAudioRecorder
{
    // The driver owns its buffers. Copy in the callback, mix and write on one worker.
    internal sealed class Recording
    {
        private sealed class Packet
        {
            public byte[] Bytes;
            public long Position;
        }

        private readonly IWaveIn source;
        private readonly Output output;
        private readonly AudioMixer mixer;
        private readonly BlockingCollection<Packet> queue = new BlockingCollection<Packet>(128);
        private readonly object gate = new object();
        private readonly Stopwatch clock = new Stopwatch();
        private readonly long maxBytes;
        private readonly WaveFileWriter writer;
        private readonly TaskCompletionSource<Result> completion =
            new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        private Exception failure;
        private bool paused, closed;
        private int stopping;
        private long written;
        private long queuedBytes;
        private long stopAt, lastPacket;
        private bool started;
        public volatile float Left, Right;
        public bool Paused { get { lock (gate) return paused; } }
        public bool Stopping { get { return Volatile.Read(ref stopping) != 0; } }
        public int Rate { get { return mixer.Output.SampleRate; } }
        public long Frames { get { return Interlocked.Read(ref written); } }
        public Task<Result> Done { get { return completion.Task; } }
        public string Temp { get { return output.Temp; } }
        public bool Waiting { get { lock(gate) return !paused && Position()-lastPacket > Rate*2L; } }
        public long DisplayFrames
        {
            get
            {
                lock(gate)
                {
                    long delivered=Frames;
                    long gap=Position()-lastPacket;
                    return delivered>0 && gap>Rate/4 ? delivered+gap : delivered;
                }
            }
        }

        // Ownership of the source is transferred here, including on constructor failure.
        public Recording(IWaveIn input, int mask, string folder, Format kind, int kbps,
            bool mono, long limit = 3900000000L)
        {
            source = input;
            try
            {
                mixer = new AudioMixer(input.WaveFormat, mask, kind == Format.Wave24 ? 24 : 16, mono);
                maxBytes = limit;
                output = new Output(folder, kind, kbps);
                var stream = new FileStream(output.Temp, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536);
                try { writer = new WaveFileWriter(stream, mixer.Output); }
                catch { stream.Dispose(); throw; }
            }
            catch { input.Dispose(); throw; }
        }

        public void Start()
        {
            if (started) throw new InvalidOperationException();
            started = true;
            source.DataAvailable += Receive;
            source.RecordingStopped += End;
            Task.Factory.StartNew(Consume, CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
            clock.Start();
            try { source.StartRecording(); }
            catch (Exception ex) { CloseQueue(ex); }
        }

        public void TogglePause()
        {
            lock (gate)
            {
                if (closed || Stopping) return;
                paused = !paused;
                if (paused) clock.Stop(); else clock.Start();
            }
        }

        public void Stop()
        {
            if (Interlocked.Exchange(ref stopping, 1) != 0) return;
            lock (gate) clock.Stop();
            try { source.StopRecording(); }
            catch (Exception ex) { CloseQueue(ex); return; }
            Task.Delay(6000).ContinueWith(delegate(Task ignored)
            {
                CloseQueue(new TimeoutException("音频设备未及时响应停止请求。"));
            }, TaskScheduler.Default);
        }

        private void Fail(Exception error)
        {
            Interlocked.CompareExchange(ref failure, error, null);
            ThreadPool.QueueUserWorkItem(delegate { Stop(); });
        }

        private long Position()
        {
            return (long)Math.Round(clock.Elapsed.TotalSeconds * Rate);
        }

        private void Receive(object sender, WaveInEventArgs e)
        {
            lock (gate)
            {
                if (paused || closed || e.BytesRecorded <= 0 || failure != null) return;
                try
                {
                    if (e.BytesRecorded > e.Buffer.Length ||
                        Interlocked.Read(ref queuedBytes) + e.BytesRecorded > 32 * 1024 * 1024)
                        throw new IOException("录音缓冲已满，请检查磁盘速度。");
                    var p = new Packet { Position = Position(), Bytes = new byte[e.BytesRecorded] };
                    lastPacket = p.Position;
                    Buffer.BlockCopy(e.Buffer, 0, p.Bytes, 0, e.BytesRecorded);
                    Interlocked.Add(ref queuedBytes, e.BytesRecorded);
                    if (!queue.TryAdd(p)) throw new IOException("音频写入跟不上设备速度。");
                }
                catch (Exception ex) { Fail(ex); }
            }
        }

        private void End(object sender, StoppedEventArgs e) { CloseQueue(e.Exception); }

        private void CloseQueue(Exception error)
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                Interlocked.Exchange(ref stopping, 1);
                clock.Stop();
                stopAt = Position();
                if (error != null) Interlocked.CompareExchange(ref failure, error, null);
                queue.CompleteAdding();
            }
        }

        private void Write(byte[] data, int length)
        {
            if (written * mixer.Output.BlockAlign + length > maxBytes)
                throw new IOException("已接近 WAV 文件大小上限，请分段录制。");
            writer.Write(data, 0, length);
            Interlocked.Add(ref written, length / mixer.Output.BlockAlign);
        }

        // WASAPI can stop sending packets between sounds. Ignore normal callback jitter.
        private void Pad(long gap, byte[] zeros)
        {
            if (gap <= Rate / 4) return;
            if (gap > Rate * 60L * 30)
                throw new IOException("设备超过 30 分钟没有数据，录音已保护性停止。");
            int align = mixer.Output.BlockAlign;
            while (gap > 0)
            {
                int n = (int)Math.Min(zeros.Length / align, gap);
                Write(zeros, n * align);
                gap -= n;
            }
        }

        private void Consume()
        {
            byte[] pcm = null;
            var zeros = new byte[mixer.Output.BlockAlign * 8192];
            long origin = 0;
            var checkpoint = Stopwatch.StartNew();
            try
            {
                foreach (var p in queue.GetConsumingEnumerable())
                {
                    Interlocked.Add(ref queuedBytes, -p.Bytes.Length);
                    int length = mixer.ConvertBlock(p.Bytes, p.Bytes.Length, ref pcm);
                    long start = p.Position - length / mixer.Output.BlockAlign;
                    if (written == 0) origin = start;
                    else Pad(start - origin - written, zeros);
                    Write(pcm, length);
                    Left = mixer.PeakLeft; Right = mixer.PeakRight;
                    if (checkpoint.ElapsedMilliseconds >= 1000)
                    {
                        writer.Flush(); // also updates the RIFF header
                        checkpoint.Restart();
                    }
                }
                if (written > 0 && failure == null) Pad(stopAt - origin - written, zeros);
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref failure, ex, null);
                Stop();
                CloseQueue(ex);
            }
            finally
            {
                try { writer.Dispose(); }
                catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
                source.DataAvailable -= Receive;
                source.RecordingStopped -= End;
                try { source.Dispose(); }
                catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
                queue.Dispose();
            }
            try { completion.TrySetResult(output.Finish(written, Rate, mixer.ClippedFrames, failure)); }
            catch (Exception ex)
            {
                completion.TrySetResult(new Result { Warning = "保存失败，请检查录音目录。" + ex.Message });
            }
        }
    }
}

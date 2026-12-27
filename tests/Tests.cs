using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using NAudio.Wave;

namespace SystemAudioRecorder
{
    internal sealed class SimulatedDevice : IWaveIn
    {
        public WaveFormat WaveFormat { get; set; }
        public event EventHandler<WaveInEventArgs> DataAvailable;
        public event EventHandler<StoppedEventArgs> RecordingStopped;
        public bool FailOnStart, FailOnStop, Disposed;
        public SimulatedDevice(int rate)
        {
            WaveFormat=NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(rate,2);
        }
        public void StartRecording() { if(FailOnStart) throw new IOException("start failure"); }
        public void StopRecording()
        {
            if(FailOnStop) throw new IOException("stop failure");
            End(null);
        }
        public void Send(byte[] data) { DataAvailable(this,new WaveInEventArgs(data,data.Length)); }
        public void End(Exception error) { RecordingStopped(this,new StoppedEventArgs(error)); }
        public void Dispose() { Disposed=true; }
    }

    internal static class Tests
    {
        private static int passed;
        private static string folder;
        private static void Check(bool condition,string name)
        {
            if(!condition) throw new Exception("FAILED: "+name);
            Console.WriteLine("PASS  "+name);
            passed++;
        }
        private static byte[] Samples(int channels,int index,int frames,float value)
        {
            var data = new float[channels*frames];
            for(int i=0;i<frames;i++) data[channels*i+index]=value;
            byte[] buf=new byte[data.Length*4];
            Buffer.BlockCopy(data,0,buf,0,buf.Length);
            return buf;
        }
        private static void Mixing()
        {
            byte[] pcm=null;
            var stereo=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
            var m=new AudioMixer(stereo,0,16,false);
            m.ConvertBlock(Samples(2,0,1,.5f),8,ref pcm);
            Check(Math.Abs(16384-BitConverter.ToInt16(pcm,0))<=1 && BitConverter.ToInt16(pcm,2)==0,"stereo separation");
            m.ConvertBlock(Samples(2,1,1,1.5f),8,ref pcm);
            Check(BitConverter.ToInt16(pcm,2)==32767 && m.ClippedFrames==1,"saturate instead of overflow");
            m.ConvertBlock(Samples(2,0,1,float.NaN),8,ref pcm);
            Check(BitConverter.ToInt16(pcm,0)==0,"non-finite samples");
            m=new AudioMixer(stereo,0,16,true);
            var bytes=Samples(2,1,256,.5f);
            m.ConvertBlock(bytes,bytes.Length,ref pcm);
            for(int i=0;i<256;i++)
                if(BitConverter.ToInt16(pcm,i*4)!=BitConverter.ToInt16(pcm,i*4+2)) throw new Exception("mono divergence");
            Check(Math.Abs(8192-BitConverter.ToInt16(pcm,0))<=1,"bit-identical dual mono after dither");
            foreach(int n in new[]{6,8,12})
            {
                m=new AudioMixer(WaveFormat.CreateIeeeFloatWaveFormat(48000,n),0,16,false);
                m.ConvertBlock(Samples(n,2,1,.5f),n*4,ref pcm);
                Check(m.PeakLeft>.05 && m.PeakRight>.05,n+" channels: dialogue reaches both sides");
            }
            var ext=new WaveFormatExtensible(48000,32,6,0x60f);
            Check(AudioMixer.Layout(ext)==0x60f,"WAVEFORMATEXTENSIBLE speaker mask");
            m=new AudioMixer(ext,0,24,false);
            m.ConvertBlock(Samples(6,4,1,.5f),24,ref pcm);
            Check(m.PeakLeft>0 && m.PeakRight==0,"side speaker routing");
            var packed=new byte[]{0,0,128,255,255,127};
            m=new AudioMixer(new WaveFormat(44100,24,2),0,24,false);
            m.ConvertBlock(packed,6,ref pcm);
            Check(BitConverter.ToString(pcm,0,6)=="00-00-80-FF-FF-7F","24-bit signed PCM passthrough");
            m=new AudioMixer(new WaveFormat(48000,16,1),0,16,false);
            m.ConvertBlock(new byte[]{1,2},2,ref pcm);
            Check(BitConverter.ToInt16(pcm,0)==513 && BitConverter.ToInt16(pcm,2)==513,"mono input mirrored");
        }
        private static Recording Start(SimulatedDevice device,Format format,long limit=3900000000L,int kbps=192)
        {
            var take=new Recording(device,0,folder,format,kbps,false,limit);
            take.Start();
            return take;
        }
        private static Result Finish(Recording take)
        {
            take.Stop();
            if(!take.Done.Wait(12000)) throw new TimeoutException("recording stuck");
            return take.Done.Result;
        }
        private static void Sessions()
        {
            var d=new SimulatedDevice(48000);
            var t=Start(d,Format.Mp3);
            var result=Finish(t);
            Check(!result.Saved && !File.Exists(t.Temp) && d.Disposed,"empty WAV never published");
            d=new SimulatedDevice(48000) { FailOnStart=true };
            t=Start(d,Format.Mp3);
            result=Finish(t);
            Check(!result.Saved && result.Warning=="start failure","driver start failure");
            d=new SimulatedDevice(48000);
            t=Start(d,Format.Wave24);
            var b=Samples(2,0,4800,.5f);
            d.Send(b); Array.Clear(b,0,b.Length);
            t.TogglePause(); Thread.Sleep(360); d.Send(b); t.TogglePause(); d.Send(b);
            result=Finish(t);
            using(var r=new WaveFileReader(result.Path))
            {
                byte[] read=new byte[6];r.Read(read,0,6);
                Check(r.Length==9600*6 && r.WaveFormat.BitsPerSample==24 && read[2]>0,"pause excluded, buffers copied, real 24-bit WAV");
            }
            d=new SimulatedDevice(48000);
            t=Start(d,Format.Wave16);
            d.Send(b);
            result=Finish(t);
            Check(result.Saved && result.Frames==4800,"delivered digital silence is valid");
            d=new SimulatedDevice(48000);
            t=Start(d,Format.Wave16);
            d.Send(b); Thread.Sleep(510); d.Send(b);
            result=Finish(t);
            Check(result.Frames>=23000 && result.Frames<96000,"fill internal render gaps");
            d=new SimulatedDevice(48000);
            t=Start(d,Format.Mp3);
            d.Send(b); d.End(new IOException("disconnect"));
            result=Finish(t);
            Check(result.Saved && File.Exists(result.Path) && result.Path.EndsWith(".wav") && result.Warning!=null,"unplug preserves WAV");
            d=new SimulatedDevice(48000) { FailOnStop=true };
            t=Start(d,Format.Mp3); d.Send(b);
            result=Finish(t);
            Check(result.Saved && result.Warning!=null && d.Disposed,"stop failure releases device");
            d=new SimulatedDevice(48000);
            t=Start(d,Format.Wave16,20000);
            d.Send(b); d.Send(b);
            result=Finish(t);
            Check(result.Frames==4800 && result.Warning!=null && File.Exists(result.Path),"WAV size limit preserves prior data");
            var output=new Output(folder,Format.Mp3,192);
            using(var w=new WaveFileWriter(output.Temp,new WaveFormat(48000,16,2))) w.Write(new byte[4000],0,4000);
            result=output.Finish(1000,48000,0,null,delegate { throw new IOException("codec unavailable"); });
            Check(result.Path==output.Wave && File.Exists(output.Wave) && !File.Exists(output.Mp3),"encoder failure preserves WAV");
        }
        private static void Boundaries()
        {
            var device=new SimulatedDevice(48000);
            bool refused=false;
            try { new Recording(device,0,"",Format.Mp3,320,false); }
            catch (ArgumentException) { refused=true; }
            Check(refused && device.Disposed,"reject blank folder, release the device");

            var output=new Output(folder,Format.Mp3,192);
            using(var w=new WaveFileWriter(output.Temp,new WaveFormat(48000,16,2)))
                w.Write(new byte[4000],0,4000);
            File.WriteAllText(output.Wave,"existing");
            var r=output.Finish(1000,48000,0,null);
            Check(File.ReadAllText(output.Wave)=="existing" && r.Path==output.Temp &&
                File.Exists(output.Temp) && r.Warning!=null,"existing WAV cannot be overwritten");
            File.Delete(output.Temp);

            output=new Output(folder,Format.Wave16,192);
            using(var w=new WaveFileWriter(output.Temp,new WaveFormat(48000,16,2)))
                w.Write(new byte[4000],0,4000);
            r=output.Finish(2000,48000,0,null);
            Check(r.Path==output.Temp && File.Exists(r.Path) && r.Warning!=null,
                "partial write kept for recovery");
            File.Delete(r.Path);
            var mix=new AudioMixer(WaveFormat.CreateIeeeFloatWaveFormat(44100,2),0,16,false);
            byte[] target=null;
            bool caught=false;
            try { mix.ConvertBlock(new byte[7],7,ref target); }
            catch(InvalidDataException) { caught=true; }
            Check(caught,"reject incomplete input frame");
            var payload=Samples(8,0,480,1f);
            for(int i=0;i<payload.Length;i+=4) Buffer.BlockCopy(BitConverter.GetBytes(1f),0,payload,i,4);
            mix=new AudioMixer(WaveFormat.CreateIeeeFloatWaveFormat(48000,8),0,24,false);
            mix.ConvertBlock(payload,payload.Length,ref target);
            Check(mix.PeakLeft<=1 && mix.PeakRight<=1 && mix.PeakLeft>.99f &&
                mix.ClippedFrames==0,"7.1 full scale headroom");
        }
        private static void Encoding()
        {
            foreach(int rate in new[]{32000,44100,48000,96000})
            foreach(int kb in new[]{128,192,256,320})
            {
                var d=new SimulatedDevice(rate);
                var t=Start(d,kb==320?Format.Both:Format.Mp3,3900000000L,kb);
                var signal=Samples(2,0,rate/10,.15f);
                for(int i=0;i<10;i++) d.Send(signal);
                Result res=Finish(t);
                if(res.Warning!=null) throw new Exception(res.Warning);
                string wav=Path.ChangeExtension(res.Path,".wav");
                Check(res.Path.EndsWith(".mp3") && File.Exists(wav)==(kb==320) &&
                    new FileInfo(res.Path).Length>kb*100,rate+" Hz / "+kb+" kbps and WAV policy");
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if(args.Length>0 && args[0]=="--preview") { Preview.Render(args[1]); return 0; }
                folder=Path.Combine(Path.GetTempPath(),"sar-tests-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try
                {
                    Mixing(); Sessions(); Boundaries(); Encoding();
                    Check(Directory.GetFiles(folder,"*.partial.wav").Length==0,"no stale temporary WAV");
                }
                finally { Directory.Delete(folder,true); }
                Console.WriteLine(passed+" checks passed.");
                return 0;
            }
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}

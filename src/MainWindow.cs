using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace SystemAudioRecorder
{
    internal sealed class MainWindow : Form
    {
        private sealed class Device
        {
            public string Id, Name;
            public override string ToString() { return Name; }
        }
        private readonly string settings = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SystemAudioRecorder", "settings-v2.txt");
        private readonly float zoom;
        private readonly Display meter;
        private readonly ComboBox devices, format, bitrate, mode;
        private readonly TextBox folder;
        private readonly ActionButton record, pause, stop, refresh, browse, showFile;
        private readonly CheckBox global;
        private readonly Label status;
        private readonly ToolTip tip = new ToolTip { AutoPopDelay = 12000 };
        private readonly Timer timer = new Timer { Interval = 80 };
        private readonly bool preview;
        private readonly Panel canvas;
        private Recording take;
        private string lastPath, preferred, inputInfo;
        private bool registered;
        private static readonly int[] Rates = { 128,192,256,320 };

        public MainWindow(bool previewOnly = false, float previewScale = 1)
        {
            preview = previewOnly;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = UI.Bg;
            ForeColor = UI.Text;
            Text = "电脑内部音频录制器";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            using (var g = CreateGraphics())
            {
                var screen = Screen.FromControl(this).WorkingArea;
                zoom = preview ? previewScale : Math.Max(.8f, Math.Min(g.DpiX/96f,
                    Math.Min((screen.Width-36)/824f,(screen.Height-66)/618f)));
                ClientSize = new Size(Math.Min(P(824),screen.Width-30), Math.Min(P(618),screen.Height-58));
            }
            AutoScroll = true;
            canvas = new Panel { Size = new Size(P(824),P(618)), BackColor=UI.Bg };
            Controls.Add(canvas);
            canvas.Paint += PaintFrame;
            Caption("电脑内部音频录制器",80,12,370,44,21,true,UI.Text);
            Caption("SYSTEM AUDIO RECORDER    /    2.0",81,48,350,17,11,true,UI.Muted);
            var privacy = Caption("仅录制系统输出   ·   本地保存",490,21,306,34,13,false,UI.Aqua);
            privacy.TextAlign = ContentAlignment.MiddleRight;
            meter = new Display { ScaleFactor=zoom, AccessibleName="录制时间与左右声道峰值" };
            Place(meter,28,80,768,190);
            record = ButtonAt("●    开始录制    F9",28,286,288,52,Start,16);
            record.Fill = UI.Red; record.Primary = true;
            pause = ButtonAt("暂停    F10",328,286,213,52,Toggle,15);
            stop = ButtonAt("停止并保存    F11",553,286,243,52,Stop,15);
            Caption("输出设备",28,359,84,34);
            devices = Selector("输出设备",118,362,550);
            refresh = ButtonAt("刷新设备",680,359,116,34,RefreshDevices);
            Caption("保存位置",28,409,84,34);
            folder = new TextBox { BackColor=UI.Input, ForeColor=UI.Text, BorderStyle=BorderStyle.FixedSingle,
                Font=UI.Face(15*zoom), AccessibleName="录音保存目录", MaxLength=225 };
            Place(folder,118,414,421,29);
            browse = ButtonAt("选择目录",551,409,117,34,Browse);
            ButtonAt("打开目录",680,409,116,34,OpenFolder);

            Caption("导出格式",28,460,86,34);
            format = Selector("导出格式",118,463,204,"MP3","WAV · 24 位","WAV · 16 位","MP3 + WAV · 16 位");
            Caption("码率",338,460,48,34);
            bitrate = Selector("MP3 码率",389,463,134,"128 kbps","192 kbps","256 kbps","320 kbps");
            Caption("声道",536,460,48,34);
            mode = Selector("声道处理",589,463,207,"立体声 · 自动混合","双声道相同");
            tip.SetToolTip(mode,"立体声保留左右差异，多声道按位置混合。双声道相同将两侧取平均后复制。");
            tip.SetToolTip(format,"剪辑推荐 WAV 24 位。MP3 体积更小。双格式同时保留 MP3 和 16 位 WAV。");
            global = new SwitchBox { Text="启用全局快捷键    Ctrl + Alt + F9 / F10 / F11", Font=UI.Face(13*zoom),
                ForeColor=UI.Muted, Cursor=Cursors.Hand, UseVisualStyleBackColor=false };
            Place(global,28,510,465,30);
            var note=Caption("窗口内可直接使用 F9 / F10 / F11",506,510,290,30,13,false,UI.Muted);
            note.TextAlign=ContentAlignment.MiddleRight;
            status=Caption("",28,566,627,34,13,false,UI.Muted);
            showFile=ButtonAt("定位录音",680,566,116,34,Locate);
            showFile.Enabled=false;
            bitrate.SelectedIndex=3;
            folder.Text=preview ? @"D:\Recordings" : DefaultDirectory();
            if (!preview) ReadSettings();
            format.SelectedIndexChanged += delegate { Ready(); };
            bitrate.SelectedIndexChanged += delegate { Ready(); };
            devices.SelectedIndexChanged += delegate { Ready(); };
            global.CheckedChanged += delegate { RegisterKeys(); };
            timer.Tick += delegate { TickDisplay(); };
            if (preview)
            {
                devices.Items.Add("扬声器  (High Definition Audio)  ·  系统默认");
                devices.SelectedIndex=0;
                Notify("已就绪。播放声音后开始录制。",UI.Muted);
            }
            else
            {
                RefreshDevices();
                Shown += delegate { RegisterKeys(); timer.Start(); };
            }
            Ready();
        }

        private static string DefaultDirectory()
        {
            string root=Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (String.IsNullOrEmpty(root)) root=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(root,"系统录音");
        }
        private int P(int value) { return (int)Math.Round(value*zoom); }
        private void Place(Control control,int x,int y,int w,int h)
        {
            control.SetBounds(P(x),P(y),P(w),P(h)); canvas.Controls.Add(control);
        }
        private Label Caption(string text,int x,int y,int w,int h,int size=14,bool bold=false,Color? color=null)
        {
            var label = new Label { Text=text, Font=UI.Face(size*zoom,bold), ForeColor=color??UI.Muted,
                UseMnemonic=false, TextAlign=ContentAlignment.MiddleLeft, AutoEllipsis=true };
            Place(label,x,y,w,h); return label;
        }
        private ActionButton ButtonAt(string text,int x,int y,int w,int h,Action action,int size=13)
        {
            var b = new ActionButton { Text=text, Font=UI.Face(size*zoom,true) };
            b.Click += delegate { if (!preview) action(); };
            Place(b,x,y,w,h); return b;
        }
        private ComboBox Selector(string name,int x,int y,int width,params string[] options)
        {
            var box=new SelectorBox { AccessibleName=name, DropDownStyle=ComboBoxStyle.DropDownList,
                BackColor=UI.Input, ForeColor=UI.Text, Font=UI.Face(14*zoom), FlatStyle=FlatStyle.Flat,
                DrawMode=DrawMode.OwnerDrawFixed, ItemHeight=P(26), IntegralHeight=true };
            box.DrawItem += delegate(object s, DrawItemEventArgs a)
            {
                if (a.Index < 0 || a.Index >= box.Items.Count) return;
                bool hover = (a.State & DrawItemState.Selected) != 0 && box.DroppedDown;
                using (var brush = new SolidBrush(hover ? UI.Line : UI.Input))
                    a.Graphics.FillRectangle(brush,a.Bounds);
                var bounds = Rectangle.Inflate(a.Bounds,-P(6),0);
                UI.Caption(a.Graphics,box.Items[a.Index].ToString(),box.Font,box.Enabled?UI.Text:UI.Muted,bounds);
            };
            box.Items.AddRange(options);
            if (options.Length > 0) box.SelectedIndex=0;
            Place(box,x,y,width,31);
            return box;
        }
        private void PaintFrame(object s,PaintEventArgs e)
        {
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            UI.Logo(e.Graphics,P(28),P(19),P(40));
            using(var pen=new Pen(UI.Line))
                e.Graphics.DrawLine(pen,P(28),P(552),P(796),P(552));
        }
        private void Notify(string text, Color color)
        {
            status.Text=text; status.ForeColor=color; tip.SetToolTip(status,text);
        }
        private Format Kind { get { return (Format)format.SelectedIndex; } }
        private void Ready()
        {
            bool idle = take == null;
            record.Enabled=idle && devices.SelectedIndex>=0;
            stop.Enabled=pause.Enabled=!idle && !take.Stopping;
            pause.Text=!idle && take.Paused ? "继续    F10" : "暂停    F10";
            stop.Fill=idle ? UI.Input : Color.FromArgb(150,53,62);
            devices.Enabled=refresh.Enabled=folder.Enabled=browse.Enabled=mode.Enabled=format.Enabled=idle;
            bitrate.Enabled=idle && (Kind==Format.Mp3 || Kind==Format.Both);
            showFile.Enabled=idle && lastPath!=null;
            if (idle && lastPath==null)
            {
                meter.Detail = "WASAPI   /   " + format.Text + (bitrate.Enabled ? "   ·   "+bitrate.Text : "");
                meter.Invalidate();
            }
        }

        private void RefreshDevices()
        {
            var prior=devices.SelectedItem as Device;
            string desired=prior==null?preferred:prior.Id;
            devices.Items.Clear();
            try
            {
                using(var api=new MMDeviceEnumerator())
                {
                    string defaultId=null;
                    try { using(var d=api.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia)) defaultId=d.ID; }
                    catch (COMException) { }
                    int index=-1, fallback=0;
                    var list=api.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active);
                    for(int i=0;i<list.Count;i++)
                    {
                        using(var d=list[i])
                        {
                            bool system=d.ID==defaultId;
                            int k=devices.Items.Add(new Device { Id=d.ID, Name=d.FriendlyName+(system?"  ·  系统默认":"") });
                            if (d.ID==desired) index=k;
                            if (system) fallback=k;
                        }
                    }
                    if (devices.Items.Count>0) devices.SelectedIndex=index<0?fallback:index;
                }
                bool ok=devices.SelectedIndex>=0;
                Notify(ok?"已就绪。播放声音后开始录制。":"没有输出设备，请连接耳机或扬声器后刷新。",ok?UI.Muted:UI.Gold);
            }
            catch(Exception e) { Notify("无法读取设备。"+e.Message,UI.Gold); }
            Ready();
        }

        private void Browse()
        {
            using(var dialog=new FolderBrowserDialog { Description="选择录音保存目录", SelectedPath=folder.Text.Trim() })
                if(dialog.ShowDialog(this)==DialogResult.OK) folder.Text=dialog.SelectedPath;
        }
        private void OpenFolder()
        {
            try
            {
                var path=Directory.CreateDirectory(folder.Text.Trim()).FullName;
                Process.Start("explorer.exe","\""+path+"\"");
            }
            catch(Exception ex) { Notify(ex.Message,UI.Gold); }
        }
        private void Locate()
        {
            try
            {
                if (!File.Exists(lastPath)) { Notify("找不到这份录音，文件可能已移动。",UI.Gold); return; }
                Process.Start("explorer.exe","/select,\""+lastPath+"\"");
            }
            catch(Exception ex) { Notify(ex.Message,UI.Gold); }
        }


        private async void Start()
        {
            if (!record.Enabled || take!=null || preview) return;
            try
            {
                var device=(Device)devices.SelectedItem;
                int mask;
                IWaveIn capture;
                using (var api = new MMDeviceEnumerator())
                using (var endpoint = api.GetDevice(device.Id))
                {
                    using (var client=endpoint.AudioClient) mask=AudioMixer.Layout(client.MixFormat);
                    capture=new WasapiLoopbackCapture(endpoint);
                }
                var input=capture.WaveFormat;
                inputInfo=(input.SampleRate/1000.0).ToString("0.###")+" kHz   ·   "+input.Channels+" 声道输入   ·   "+format.Text;
                take=new Recording(capture,mask,folder.Text.Trim(),Kind,Rates[bitrate.SelectedIndex],mode.SelectedIndex==1);
                SaveSettings();
                meter.Clear();
                lastPath=null;
                meter.State="等待系统声音"; meter.Tint=UI.Gold;
                meter.Detail=inputInfo;
                Notify("已开始监听所选设备。没有声音时，请检查播放设备是否一致。", UI.Muted);
                take.Start();
                Ready();
                var result=await take.Done;
                timer.Stop();
                lastPath=result.Path;
                meter.Time=Duration(result.Frames,result.Rate);
                meter.State=result.Saved?(result.Warning==null?"已保存":"请检查录音"):"未保存";
                meter.Tint=result.Warning==null?UI.Aqua:UI.Gold;
                meter.Detail=result.Saved?Path.GetFileName(result.Path):"WASAPI  /  LOOPBACK";
                meter.L=meter.R=0;
                if (result.Warning!=null) Notify(result.Warning,UI.Gold);
                else if(result.Clipped>0) Notify("已保存。检测到过载，请适当降低播放音量。",UI.Gold);
                else Notify(Kind==Format.Both?"MP3 和 WAV 均已保存。":"保存成功。可点击右侧按钮定位录音。",UI.Aqua);
            }
            catch(Exception ex)
            {
                meter.State="无法录制"; meter.Tint=UI.Gold;
                Notify("请检查设备与保存位置。"+ex.Message,UI.Gold);
            }
            finally
            {
                take=null; Ready(); meter.Invalidate(); timer.Start();
            }
        }
        private static string Duration(long frames,int rate)
        {
            long n=rate>0?frames/rate:0;
            return String.Format("{0:00}:{1:00}:{2:00}",n/3600,n/60%60,n%60);
        }
        private void Stop()
        {
            if(take==null || take.Stopping) return;
            take.Stop(); Ready(); TickDisplay();
        }
        private void Toggle()
        {
            if(take==null || take.Stopping) return;
            take.TogglePause(); Ready(); TickDisplay();
        }
        private void TickDisplay()
        {
            if(take==null) return;
            bool ending=take.Stopping, paused=take.Paused;
            long frames=take.DisplayFrames;
            bool waiting=frames==0 || take.Waiting;
            string state=ending?"正在保存…":paused?"已暂停":waiting?"等待系统声音":"正在录制";
            if(meter.State!=state)
            {
                meter.State=state;
                Ready();
                meter.Tint=ending?UI.Aqua:paused||waiting?UI.Gold:UI.Red;
                if(ending) Notify("正在封存 WAV 并检查输出，请稍候。",UI.Muted);
                else if(paused) Notify("已暂停。暂停期间的声音不会写入文件。",UI.Gold);
                else if(!waiting) Notify("正在录制所选设备上的全部声音。",UI.Muted);
                else Notify("请播放声音，并确认选择了正确的设备。",UI.Muted);
            }
            meter.Time=Duration(frames,take.Rate);
            if (!ending && !paused) meter.Step(take.Left,take.Right);
            else { meter.L=meter.R=0; meter.Invalidate(); }
            take.Left=take.Right=0;
        }

        private void ReadSettings()
        {
            try
            {
                string[] data=File.ReadAllLines(settings);
                if (data.Length!=6) return;
                if (Path.IsPathRooted(data[0])) folder.Text=data[0];
                preferred=data[1];
                ComboBox[] boxes={format,bitrate,mode};
                for(int i=0;i<boxes.Length;i++)
                {
                    int k;
                    if(Int32.TryParse(data[i+2],out k)&&k>=0&&k<boxes[i].Items.Count) boxes[i].SelectedIndex=k;
                }
                global.Checked=data[5]=="1";
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
            catch(ArgumentException) { }
        }
        private void SaveSettings()
        {
            if(preview) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                var d=devices.SelectedItem as Device;
                File.WriteAllLines(settings,new [] { folder.Text.Trim(),d==null?"":d.Id,
                    format.SelectedIndex.ToString(),bitrate.SelectedIndex.ToString(),
                    mode.SelectedIndex.ToString(),global.Checked?"1":"0" });
            }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr handle,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr handle,int id);
        private void UnregisterKeys()
        {
            if(!registered) return;
            for(int i=0;i<3;i++) UnregisterHotKey(Handle,910+i);
            registered=false;
        }
        private void RegisterKeys()
        {
            if (preview) return;
            UnregisterKeys();
            if(!global.Checked) return;
            registered=true;
            for(int i=0;i<3;i++)
            {
                if(RegisterHotKey(Handle,910+i,0x4003,(uint)Keys.F9+(uint)i)) continue;
                UnregisterKeys();
                global.Checked=false;
                Notify("快捷键已被占用。仍可在本窗口使用 F9、F10 和 F11。",UI.Gold);
                return;
            }
            Notify("全局快捷键已启用。最小化时也可使用 Ctrl + Alt + F9 / F10 / F11。",UI.Aqua);
        }
        private void Shortcut(int n)
        {
            if (preview || !Enabled || Application.OpenForms.Count==0) return;
            if(n==0) Start(); else if(n==1) Toggle(); else if(n==2) Stop();
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(keyData>=Keys.F9 && keyData<=Keys.F11)
            {
                if ((msg.LParam.ToInt64() & (1L<<30))==0) Shortcut((int)keyData-(int)Keys.F9);
                return true;
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void WndProc(ref Message msg)
        {
            if(msg.Msg==0x0312 && registered) { Shortcut(msg.WParam.ToInt32()-910); return; }
            base.WndProc(ref msg);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(take!=null)
            {
                e.Cancel=true;
                Notify("请先停止录制，等待文件保存完成后再退出。",UI.Gold);
                return;
            }
            UnregisterKeys(); SaveSettings(); base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing) { UnregisterKeys(); timer.Dispose(); tip.Dispose(); }
            base.Dispose(disposing);
        }

#if TEST
        // Render a documentation example without opening any audio device.
        internal void Example()
        {
            if (!preview) throw new InvalidOperationException();
            meter.Time="00:02:36"; meter.State="正在录制"; meter.Tint=UI.Red;
            meter.Detail="48 kHz   ·   2 声道输入   ·   MP3";
            var random=new Random(27);
            for(int i=0;i<104;i++)
            {
                double envelope=Math.Abs(Math.Sin(i*.113)*.66+Math.Sin(i*.27)*.34);
                float v=(float)(envelope*envelope*(.2+.7*random.NextDouble()));
                meter.Step(v,v*.75f);
            }
            meter.L=.63f; meter.R=.41f;
            pause.Enabled=stop.Enabled=true;
            record.Enabled=false;
            stop.Fill=Color.FromArgb(150,53,62);
            devices.Enabled=folder.Enabled=mode.Enabled=format.Enabled=bitrate.Enabled=refresh.Enabled=browse.Enabled=false;
            Notify("正在录制所选设备上的全部声音。",UI.Muted);
        }
#endif
    }
}

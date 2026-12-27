using System;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("电脑内部音频录制器")]
[assembly: AssemblyProduct("SystemAudioRecorder")]
[assembly: AssemblyCompany("SystemAudioRecorder contributors")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace SystemAudioRecorder
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainWindow());
        }
    }
}

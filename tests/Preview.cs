using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SystemAudioRecorder
{
    internal static class Preview
    {
        internal static void Render(string root)
        {
            Directory.CreateDirectory(root);
            int[] sizes={16,24,32,48,64,128,256};
            using (var writer=new BinaryWriter(File.Create(Path.Combine(root,"recorder.ico"))))
            {
                writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
                int offset=6+16*sizes.Length;
                byte[][] images=new byte[sizes.Length][];
                for(int i=0;i<sizes.Length;i++)
                {
                    int n=sizes[i];
                    using(var b=new Bitmap(n,n))
                    using(var g=Graphics.FromImage(b))
                    using(var stream=new MemoryStream())
                    {
                        g.SmoothingMode=SmoothingMode.AntiAlias;
                        UI.Logo(g,0,0,n);
                        b.Save(stream,ImageFormat.Png);
                        images[i]=stream.ToArray();
                    }
                    writer.Write((byte)n);writer.Write((byte)n);
                    writer.Write((short)0);writer.Write((short)1);writer.Write((short)32);
                    writer.Write(images[i].Length);writer.Write(offset);
                    offset+=images[i].Length;
                }
                foreach(byte[] data in images) writer.Write(data);
            }
            foreach(float scale in new[]{1f,1.5f,.8f})
            using(var form=new MainWindow(true,scale))
            {
                form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-12000,-12000);
                form.ShowInTaskbar=false;
                form.Show();
                Application.DoEvents();
                var body=form.Controls[0];
                using(var b=new Bitmap(body.Width,body.Height))
                {
                    body.DrawToBitmap(b,body.ClientRectangle);
                    b.Save(Path.Combine(root,"idle-"+(int)(scale*100)+".png"));
                    form.Example();
                    Application.DoEvents();
                    body.DrawToBitmap(b,body.ClientRectangle);
                    b.Save(Path.Combine(root,"recording-"+(int)(scale*100)+".png"));
                }
                form.Close();
            }
        }
    }
}

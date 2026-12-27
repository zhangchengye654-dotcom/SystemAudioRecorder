using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SystemAudioRecorder
{
    internal static class UI
    {
        public static readonly Color Bg = Color.FromArgb(16, 20, 28), Surface = Color.FromArgb(26,32,43),
            Input = Color.FromArgb(36,44,58), Line = Color.FromArgb(51,62,79), Text = Color.FromArgb(240,245,252),
            Muted = Color.FromArgb(162,177,199), Aqua = Color.FromArgb(94,231,202), Red = Color.FromArgb(255,106,111),
            Gold = Color.FromArgb(255,197,104), Blue = Color.FromArgb(116,180,255);
        public static Font Face(float size, bool bold = false, string family = "Microsoft YaHei UI")
        {
            return new Font(family, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        public static void Box(Graphics g, Color color, float x, float y, float w, float h, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(w,h));
            if (d <= 0) return;
            using (var path = new GraphicsPath())
            using (var b = new SolidBrush(color))
            {
                path.AddArc(x,y,d,d,180,90); path.AddArc(x+w-d,y,d,d,270,90);
                path.AddArc(x+w-d,y+h-d,d,d,0,90); path.AddArc(x,y+h-d,d,d,90,90);
                path.CloseFigure(); g.FillPath(b,path);
            }
        }
        public static void Logo(Graphics g, float x, float y, float size)
        {
            float u = size / 32;
            Box(g, Aqua,x,y,size,size,9*u);
            int[] bars = { 6, 13, 22, 12, 6 };
            for (int i=0;i<5;i++)
                Box(g, Bg, x+u*(5+i*4.75f), y+u*(16-bars[i]/2f), 3*u, bars[i]*u,1.5f*u);
        }
        public static void Caption(Graphics g, string text, Font font, Color color, Rectangle rect,
            TextFormatFlags align = TextFormatFlags.Left)
        {
            TextRenderer.DrawText(g,text,font,rect,color,align | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class SelectorBox : ComboBox
    {
        public SelectorBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(UI.Bg);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float u=Font.Size/14f;
            UI.Box(g,Focused?UI.Aqua:UI.Line,0,0,Width,Height,6*u);
            UI.Box(g,Enabled?UI.Input:UI.Surface,1,1,Width-2,Height-2,5*u);
            var color=Enabled?UI.Text:UI.Muted;
            int pad=(int)(10*u);
            UI.Caption(g,SelectedItem==null?"":SelectedItem.ToString(),Font,color,
                new Rectangle(pad,0,Width-pad*4,Height));
            float cx=Width-16*u, cy=Height/2f;
            using(var p=new Pen(UI.Muted,1.6f*u))
                g.DrawLines(p,new[]{new PointF(cx-4*u,cy-2*u),new PointF(cx,cy+2*u),new PointF(cx+4*u,cy-2*u)});
        }
    }

    internal sealed class SwitchBox : CheckBox
    {
        public SwitchBox() { DoubleBuffered=true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            float u=Height/30f;
            var g=e.Graphics;
            g.Clear(UI.Bg);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            UI.Box(g,Checked?UI.Aqua:UI.Line,0,6*u,34*u,18*u,9*u);
            using(var brush=new SolidBrush(Checked?UI.Bg:UI.Muted))
                g.FillEllipse(brush,(Checked?19:3)*u,9*u,12*u,12*u);
            UI.Caption(g,Text,Font,Focused?UI.Text:UI.Muted,new Rectangle((int)(44*u),0,Width-(int)(44*u),Height));
            if(Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g,ClientRectangle,UI.Text,UI.Bg);
        }
    }

    internal sealed class ActionButton : Button
    {
        public Color Fill = UI.Input;
        public bool Primary;
        private bool hot, down;
        public ActionButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            BackColor = UI.Bg;
            UseVisualStyleBackColor = false;
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var c = Enabled ? (down ? ControlPaint.Dark(Fill,.12f) : hot ? ControlPaint.Light(Fill,.18f) : Fill) : UI.Surface;
            UI.Box(g, c, 0,0,Width,Height,Height*.21f);
            UI.Caption(g, Text, Font, Enabled ? (Primary ? UI.Bg : UI.Text) : Color.FromArgb(115,130,151),
                ClientRectangle,TextFormatFlags.HorizontalCenter);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),UI.Text,c);
        }
    }

    internal sealed class Display : Control
    {
        internal string Time = "00:00:00", State = "准备就绪", Detail = "WASAPI  /  LOOPBACK";
        internal Color Tint = UI.Aqua;
        internal float L, R;
        private const int Count = 104;
        private readonly float[] history = new float[Count];
        internal float ScaleFactor = 1;
        public Display() { DoubleBuffered = true; BackColor = UI.Bg; }
        public void Step(float l, float r)
        {
            L = Math.Max(l,L*.76f); R = Math.Max(r,R*.76f);
            Array.Copy(history,1,history,0,Count-1);
            history[Count-1] = Math.Min(1,(float)Math.Sqrt(Math.Max(l,r)));
            Invalidate();
        }
        public void Clear()
        {
            L = R = 0; Array.Clear(history,0,Count); Time = "00:00:00"; Invalidate();
        }
        private static string Db(float n)
        {
            return n <= .001 ? "−∞" : (20*Math.Log10(n)).ToString("0.0");
        }
        private void Meter(Graphics g, int y, float v, string name, Color color)
        {
            float f = ScaleFactor;
            using (Font small = UI.Face(13*f,true,"Consolas"))
            {
                UI.Caption(g,name,small,UI.Muted,Rect(23,y-8,17,22));
                UI.Caption(g,Db(v),small,v>=1?UI.Red:UI.Muted,Rect(690,y-8,54,22),TextFormatFlags.Right);
            }
            double level = v>.001 ? 1 + Math.Log10(v)/3 : 0;
            for (int i=0; i<80; i++)
            {
                Color lit = i>=78 ? UI.Red : i>=71 ? UI.Gold : color;
                UI.Box(g,i<level*80?lit:UI.Line,(46+i*8)*f,y*f,6*f,7*f,1.5f*f);
            }
        }
        private Rectangle Rect(int x,int y,int w,int h)
        {
            float f = ScaleFactor;
            return Rectangle.Round(new RectangleF(x*f,y*f,w*f,h*f));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float f=ScaleFactor;
            UI.Box(g,UI.Surface,0,0,Width,Height,16*f);
            using (var dot = new SolidBrush(Tint)) g.FillEllipse(dot,24*f,23*f,8*f,8*f);
            using (var state=UI.Face(14*f,true))
            using (var big=UI.Face(49*f,true,"Consolas"))
            using (var info=UI.Face(13*f))
            {
                UI.Caption(g,State,state,Tint,Rect(41,11,290,30));
                UI.Caption(g,Time,big,UI.Text,Rect(20,39,301,57));
                UI.Caption(g,Detail,info,UI.Muted,Rect(24,97,324,24));
                UI.Caption(g,"dBFS",info,UI.Muted,Rect(696,96,48,22),TextFormatFlags.Right);
            }
            for (int i=0;i<Count;i++)
            {
                float h=2+history[i]*72;
                UI.Box(g,history[i]>.001?UI.Aqua:UI.Line,(329+4*i)*f,(57-h*.5f)*f,2.5f*f,h*f,1.25f*f);
            }
            Meter(g,140,L,"L",UI.Aqua); Meter(g,162,R,"R",UI.Blue);
        }
    }
}

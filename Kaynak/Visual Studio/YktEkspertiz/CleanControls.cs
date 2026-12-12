using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace YktEkspertiz
{
    sealed class CheckField:TableLayoutPanel
    {
        readonly RadioButton[] buttons=new RadioButton[3];
        readonly Color normal=Color.FromArgb(21,42,62);
        readonly Color[] selected={Color.FromArgb(47,73,94),Color.FromArgb(26,81,67),Color.FromArgb(103,64,39)};
        public int SelectedIndex
        {
            get {int x=Array.FindIndex(buttons,b=>b!=null&&b.Checked);return Math.Max(0,x);}
            set {if(value>=0&&value<buttons.Length)buttons[value].Checked=true;}
        }
        public CheckField(string label)
        {
            Dock=DockStyle.Fill;Margin=new Padding(2,0,3,0);ColumnCount=3;RowCount=1;BackColor=Color.FromArgb(13,22,36);
            string[] texts={"Denenmedi","Sorun yok","Sorun var"};
            for(int i=0;i<3;i++)
            {
                ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
                var b=new RadioButton{Text=texts[i],AccessibleName=label+" — "+texts[i],Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat,
                    ForeColor=Color.FromArgb(222,239,250),BackColor=normal,TextAlign=ContentAlignment.MiddleCenter,Dock=DockStyle.Fill,
                    Margin=new Padding(1),Font=new Font("Segoe UI",8.7f),AutoSize=false};
                b.FlatAppearance.BorderSize=1;b.FlatAppearance.BorderColor=Color.FromArgb(54,82,106);
                b.FlatAppearance.CheckedBackColor=selected[i];b.FlatAppearance.MouseOverBackColor=Color.FromArgb(38,63,83);
                int index=i;
                b.CheckedChanged+=(a,c)=>{
                    b.Text=(b.Checked?(index==1?"✓ ":index==2?"! ":"● "):"")+texts[index];
                    b.ForeColor=b.Checked?(index==1?Color.FromArgb(166,252,218):index==2?Color.FromArgb(255,208,170):Color.White):Color.FromArgb(190,214,231);
                };
                buttons[i]=b;Controls.Add(b,i,0);
            }
            SelectedIndex=0;
        }
    }

    sealed class StatusBadge:Label
    {
        public StatusBadge(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor??Color.FromArgb(18,36,54));
            if(Width<24||Height<10)return;
            var size=TextRenderer.MeasureText(g,Text,Font,new Size(Width,Height),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine);
            int badgeWidth=Math.Min(Width-3,Math.Max(36,size.Width+16));
            int avatarHeight=Math.Min(25,Height-2);
            int y=(Height-avatarHeight)/2;
            var rect=new Rectangle(1,y,badgeWidth,avatarHeight);
            int radius=Math.Min(11,avatarHeight);
            using(var path=new GraphicsPath())
            using(var brush=new SolidBrush(BackColor))
            {
                path.AddArc(rect.Left,rect.Top,radius,radius,180,90);
                path.AddArc(rect.Right-radius,rect.Top,radius,radius,270,90);
                path.AddArc(rect.Right-radius,rect.Bottom-radius,radius,radius,0,90);
                path.AddArc(rect.Left,rect.Bottom-radius,radius,radius,90,90);
                path.CloseFigure();g.FillPath(brush,path);
            }
            TextRenderer.DrawText(g,Text,Font,Rectangle.Inflate(rect,-6,0),ForeColor,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
        }
    }

    // The header and every row use the same measured viewport width.
    // Vertical movement is in whole rows, including at the lower limit.
    sealed class ClipScroll:Panel
    {
        readonly Panel clip=new Panel{AutoScroll=false,TabStop=false};
        Control content;
        int firstRow,visibleRowCount,wheelRemainder;
        bool arranging;
        const int LogicalRowHeight=35;
        int PixelRow=>Math.Max(1,(int)Math.Round(LogicalRowHeight*DeviceDpi/96d));
        public ClipScroll()
        {
            AutoScroll=false;TabStop=true;SetStyle(ControlStyles.Selectable|ControlStyles.OptimizedDoubleBuffer,true);
            AccessibleName="Bileşen tablosu. Fare tekerleği veya Page Up ve Page Down ile kaydır.";
            Controls.Add(clip);
            MouseWheel+=Wheel;clip.MouseWheel+=Wheel;
            MouseDown+=(s,e)=>Focus();clip.MouseDown+=(s,e)=>Focus();
            DpiChangedAfterParent+=(s,e)=>ArrangeContent();
        }
        public void SetContent(Control child,int numberOfRows)
        {
            content=child;visibleRowCount=numberOfRows;
            child.Dock=DockStyle.None;child.Anchor=AnchorStyles.Top|AnchorStyles.Left;
            child.AutoSize=false;child.Margin=new Padding(0);clip.Controls.Add(child);
            Wire(child);
            ArrangeContent();
        }
        void Wire(Control c)
        {
            c.MouseWheel+=Wheel;
            if(c is Label||c is Panel)c.MouseDown+=(s,e)=>{if(!ContainsFocus)Focus();};
            if(c is TextBox || c is Button)c.Enter+=(s,e)=>BringChildIntoView(c);
            foreach(Control ch in c.Controls)Wire(ch);
        }
        void BringChildIntoView(Control c)
        {
            if(content==null||!c.IsHandleCreated||!content.IsHandleCreated||c.Parent==null||arranging)return;
            var p=content.PointToClient(c.Parent.PointToScreen(c.Location));
            int target=Math.Max(0,p.Y)/PixelRow;
            int shown=Math.Max(1,ClientSize.Height/PixelRow);
            if(target<firstRow)firstRow=target;
            else if(target>=firstRow+shown)firstRow=target-shown+1;
            ArrangeContent();
        }
        void Wheel(object sender,MouseEventArgs e)
        {
            if(e is HandledMouseEventArgs done&&done.Handled)return;
            wheelRemainder+=e.Delta;
            int steps=wheelRemainder/120;
            if(steps!=0){wheelRemainder-=steps*120;ScrollBy(-steps*2);}
            if(e is HandledMouseEventArgs handled)handled.Handled=true;
        }
        void ScrollBy(int rows){firstRow=Math.Max(0,firstRow+rows);ArrangeContent();}
        public void ResetScroll(){firstRow=0;wheelRemainder=0;ArrangeContent();}
        public void UpdateRows(int count)
        {
            visibleRowCount=Math.Max(0,count);
            ArrangeContent();
        }
        protected override void OnResize(EventArgs e){base.OnResize(e);ArrangeContent();}
        void ArrangeContent()
        {
            if(content==null||arranging||ClientSize.Width<=0||ClientSize.Height<=0)return;
            arranging=true;
            try
            {
                int step=PixelRow;
                int shown=Math.Max(1,ClientSize.Height/step);
                firstRow=Math.Min(firstRow,Math.Max(0,visibleRowCount-shown));
                int viewHeight=Math.Min(ClientSize.Height,shown*step);
                clip.Bounds=new Rectangle(0,0,ClientSize.Width,viewHeight);
                if(content is TableLayoutPanel grid)
                {
                    grid.SuspendLayout();
                    foreach(RowStyle row in grid.RowStyles)
                        if(row.Height>0&&row.Height!=step)row.Height=step;
                    content.Bounds=new Rectangle(0,-firstRow*step,ClientSize.Width,visibleRowCount*step);
                    grid.ResumeLayout(true);
                }
                else content.Bounds=new Rectangle(0,-firstRow*step,ClientSize.Width,visibleRowCount*step);
            }
            finally{arranging=false;}
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key)
        {
            if(key==Keys.PageUp||key==Keys.PageDown)
            {
                ScrollBy((key==Keys.PageUp?-1:1)*Math.Max(1,ClientSize.Height/PixelRow-1));return true;
            }
            if(Focused&&key==Keys.Home){ResetScroll();return true;}
            if(Focused&&key==Keys.End){firstRow=visibleRowCount;ArrangeContent();return true;}
            return base.ProcessCmdKey(ref m,key);
        }
    }
}

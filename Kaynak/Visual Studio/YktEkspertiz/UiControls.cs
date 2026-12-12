using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace YktEkspertiz
{
    sealed class ModelField:UserControl
    {
        static readonly Color Base=Color.FromArgb(17,36,54), Rim=Color.FromArgb(55,85,110), Ink=Color.FromArgb(229,243,252), Mint=Color.FromArgb(125,238,195);
        readonly TextBox edit=new TextBox();
        readonly Label hint=new Label();
        readonly Button arrow=new Button();
        string[] options=Array.Empty<string>();
        ContextMenuStrip popup;


        public override string Text {get=>edit?.Text??"";set {if(edit!=null)edit.Text=value??"";}}
        public ModelField()
        {
            Height=30;BackColor=Rim;Padding=new Padding(1);Margin=new Padding(8,4,8,4);
            SetStyle(ControlStyles.OptimizedDoubleBuffer,true);
            var interior=new TableLayoutPanel{BackColor=Base,Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0),Padding=new Padding(2)};
            interior.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            interior.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,29));
            interior.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            arrow.Text="⌄";arrow.ForeColor=Mint;arrow.BackColor=Base;arrow.FlatStyle=FlatStyle.Flat;
            arrow.FlatAppearance.BorderSize=0;arrow.Dock=DockStyle.Right;arrow.Width=28;arrow.TabStop=false;
            arrow.Click+=(s,e)=>OpenList();
            edit.BackColor=Base;edit.ForeColor=Ink;edit.BorderStyle=BorderStyle.None;edit.MaxLength=180;
            edit.Dock=DockStyle.Fill;edit.Margin=new Padding(5,4,1,1);arrow.Margin=new Padding(0);arrow.Dock=DockStyle.Fill;
            edit.TextChanged+=(s,e)=>{RefreshHint();OnTextChanged(EventArgs.Empty);};
            edit.Enter+=(s,e)=>RefreshHint();edit.Leave+=(s,e)=>RefreshHint();
            edit.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.F4||(e.Alt&&e.KeyCode==Keys.Down)){e.SuppressKeyPress=true;OpenList();}};
            var editCell=new Panel{Dock=DockStyle.Fill,Margin=new Padding(5,3,0,0),BackColor=Base};
            hint.Text="Model seç veya yaz";hint.ForeColor=Color.FromArgb(154,181,201);hint.BackColor=Base;
            hint.Dock=DockStyle.Fill;hint.TextAlign=ContentAlignment.TopLeft;hint.Click+=(s,e)=>edit.Focus();
            editCell.Controls.Add(edit);editCell.Controls.Add(hint);hint.BringToFront();
            interior.Controls.Add(editCell,0,0);interior.Controls.Add(arrow,1,0);Controls.Add(interior);
            RefreshHint();
        }
        void RefreshHint(){hint.Visible=edit.TextLength==0&&!edit.Focused;}
        public void SetOptions(IEnumerable<string> names)
        {
            options=names.Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        void OpenList()
        {
            popup?.Dispose();
            popup=new ContextMenuStrip{BackColor=Base,ForeColor=Ink,ShowImageMargin=false,MaximumSize=new Size(420,400),Renderer=new DarkMenu()};
            string needle=Text.Trim();
            bool selected=options.Any(n=>string.Equals(n.Trim(),needle,StringComparison.OrdinalIgnoreCase));
            var matches=(needle.Length==0||selected?options:options.Where(n=>n.IndexOf(needle,StringComparison.CurrentCultureIgnoreCase)>=0)).Take(32).ToArray();
            if(matches.Length==0)popup.Items.Add(new ToolStripMenuItem("Eşleşme yok · elle yazabilirsin"){Enabled=false,ForeColor=Ink});
            foreach(var n in matches)
            {
                var item=new ToolStripMenuItem(n){ForeColor=Ink,BackColor=Base,AutoToolTip=true,ToolTipText=n};
                item.Click+=(s,e)=>{Text=n;edit.SelectionLength=0;edit.SelectionStart=edit.TextLength;};
                popup.Items.Add(item);
            }
            popup.Show(this,new Point(0,Height));
        }
        protected override void Dispose(bool disposing){if(disposing)popup?.Dispose();base.Dispose(disposing);}
        sealed class DarkMenu:ToolStripProfessionalRenderer
        {
            public DarkMenu():base(new Palette()){RoundedEdges=false;}
            sealed class Palette:ProfessionalColorTable
            {
                public override Color MenuBorder=>Rim;
                public override Color ToolStripDropDownBackground=>Base;
                public override Color MenuItemSelected=>Color.FromArgb(33,64,79);
                public override Color MenuItemBorder=>Rim;
            }
        }
    }
    sealed class RoundButton:Button
    {
        readonly bool primary;
        bool hover;
        public RoundButton(bool primary){this.primary=primary;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnEnabledChanged(EventArgs e){Invalidate();base.OnEnabledChanged(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor??Color.FromArgb(13,22,36));
            var c=primary?(Enabled?Color.FromArgb(125,238,195):Color.FromArgb(43,91,80)):
                hover&&Enabled?Color.FromArgb(31,60,82):Color.FromArgb(19,39,58);
            var ink=!Enabled?Color.FromArgb(139,159,177):primary?Color.FromArgb(9,33,32):Color.FromArgb(237,247,255);
            int d=14;var r=new Rectangle(1,1,Math.Max(15,Width-3),Math.Max(15,Height-3));
            using(var path=new GraphicsPath())
            using(var fill=new SolidBrush(c))
            using(var line=new Pen(primary?c:Color.FromArgb(58,87,113),1))
            {
                path.AddArc(r.Left,r.Top,d,d,180,90);
                path.AddArc(r.Right-d,r.Top,d,d,270,90);
                path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
                path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
                path.CloseFigure();g.FillPath(fill,path);g.DrawPath(line,path);
            }
            TextRenderer.DrawText(g,Text,Font,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(r,-4,-4),ink,c);
        }
    }
    sealed class HeroBanner:Panel
    {
        readonly Bitmap logo;
        static readonly Color TitleInk=Color.FromArgb(237,247,255), Accent=Color.FromArgb(125,238,195), Pale=Color.FromArgb(181,203,220);
        public HeroBanner(Icon icon)
        {
            using(var size=new Icon(icon,64,64)) logo=size.ToBitmap();
            AccessibleName="YKT Ekspertiz — Donanım taraması ve ilan karşılaştırması";
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            int h=ClientSize.Height, side=Math.Min(62,Math.Max(24,h-15)), x=side+36;
            var bounds=new Rectangle(14,(h-side)/2,side,side);
            g.DrawImage(logo,bounds);
            using(var divider=new Pen(Color.FromArgb(51,80,105)))
                g.DrawLine(divider,x-11,13,x-11,Math.Max(13,h-13));
            int width=Math.Max(1,ClientSize.Width-x-14);
            const TextFormatFlags flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding;
            using(var label=new Font("Segoe UI",11,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var headline=new Font("Segoe UI",Math.Min(30,Math.Max(20,h-47)),FontStyle.Bold,GraphicsUnit.Pixel))
            using(var subtitle=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(g,"DONANIM RAPORU / SÜRÜM 0.6.11",label,new Rectangle(x,8,width,16),Accent,flags);
                TextRenderer.DrawText(g,"YKT Ekspertiz",headline,new Rectangle(x,23,width,Math.Max(22,h-48)),TitleInk,flags);
                TextRenderer.DrawText(g,"Donanım taraması ve ilan karşılaştırması",subtitle,new Rectangle(x,Math.Max(48,h-23),width,18),Pale,flags);
            }
        }
        protected override void Dispose(bool disposing){if(disposing)logo.Dispose();base.Dispose(disposing);}
    }
}

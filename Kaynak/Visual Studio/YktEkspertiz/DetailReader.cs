using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace YktEkspertiz
{
    // Keep the native edit control's wrapped text and keyboard selection,
    // but scroll it explicitly without drawing a scrollbar.
    sealed class DetailReader : TextBox
    {
        const int Wheel=0x020A, LineScroll=0x00B6;
        int remainder;
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);

        public void ResetPosition()
        {
            remainder=0;
            Select(0,0);
            ScrollToCaret();
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==Wheel)
            {
                var delta=(short)((m.WParam.ToInt64()>>16)&0xffff);
                remainder+=delta;
                int notches=remainder/120;remainder%=120;
                if(notches!=0)
                {
                    var lines=SystemInformation.MouseWheelScrollLines;
                    if(lines<0)lines=Math.Max(1,ClientSize.Height/Font.Height-1);
                    if(lines>0)SendMessage(Handle,LineScroll,IntPtr.Zero,(IntPtr)(-notches*lines));
                }
                m.Result=IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }
    }
}

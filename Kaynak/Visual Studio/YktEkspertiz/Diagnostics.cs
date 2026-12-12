using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Media;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace YktEkspertiz
{
    static class Probe
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Power {public byte Ac,Flags,Percent,Reserved;public int Time,Full;}
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power p);
        public static string Battery()
        {
            return GetSystemPowerStatus(out var p)?TestResults.Battery(p.Ac,p.Flags,p.Percent):"Pil durumu okunamadı.";
        }
        public static string Network()
        {
            var adapters=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211||
                n.NetworkInterfaceType==NetworkInterfaceType.Ethernet||n.NetworkInterfaceType==NetworkInterfaceType.GigabitEthernet||
                n.NetworkInterfaceType==NetworkInterfaceType.FastEthernetFx||n.NetworkInterfaceType==NetworkInterfaceType.FastEthernetT).ToArray();
            bool HasAddress(NetworkInterface n)=>n.GetIPProperties().UnicastAddresses.Any(a=>
                (a.Address.AddressFamily==AddressFamily.InterNetwork&&!a.Address.ToString().StartsWith("169.254.",StringComparison.Ordinal)&&!System.Net.IPAddress.IsLoopback(a.Address))||
                (a.Address.AddressFamily==AddressFamily.InterNetworkV6&&!a.Address.IsIPv6LinkLocal&&!System.Net.IPAddress.IsLoopback(a.Address)));
            string Type(bool wifi)
            {
                var f=adapters.Where(n=>(n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)==wifi).ToArray();
                return f.Length==0?"bildirilmedi":f.Any(n=>n.OperationalStatus==OperationalStatus.Up&&HasAddress(n))?"bağlı, IP var":
                    f.Any(n=>n.OperationalStatus==OperationalStatus.Up)?"bağlı, kullanılabilir IP yok":"bağlı değil";
            }
            return "Wi-Fi: "+Type(true)+"  |  Ethernet: "+Type(false)+" (işletim sistemi bilgisi; sanal adaptör olabilir)";
        }
        public static Dictionary<string,string> Usb()
        {
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            using(var search=new ManagementObjectSearcher("SELECT PNPDeviceID, Name FROM Win32_PnPEntity WHERE Present=True AND (PNPClass='USB' OR PNPClass='DiskDrive' OR PNPClass='HIDClass')"))
            {
                search.Options.Timeout=TimeSpan.FromSeconds(8);
                using(var rows=search.Get())
                    foreach(ManagementObject row in rows)using(row)
                    {
                        var id=Convert.ToString(row["PNPDeviceID"]);
                        if(id.StartsWith("USB\\",StringComparison.OrdinalIgnoreCase)||id.StartsWith("USBSTOR\\",StringComparison.OrdinalIgnoreCase))
                            result[id]=Convert.ToString(row["Name"]);
                    }
            }
            return result;
        }
        public static byte[] Tone()
        {
            const int rate=16000, count=rate*2/3;
            using(var m=new MemoryStream())
            using(var w=new BinaryWriter(m))
            {
                foreach(var c in "RIFF")w.Write((byte)c);
                w.Write(36+count*2);
                foreach(var c in "WAVEfmt ")w.Write((byte)c);
                w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
                foreach(var c in "data")w.Write((byte)c);
                w.Write(count*2);
                for(int i=0;i<count;i++)w.Write((short)(3200*Math.Min(1,Math.Min(i,count-1-i)/400.0)*Math.Sin(i*2*Math.PI*523.25/rate)));
                return m.ToArray();
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack=2)]
        struct WaveFormat { public ushort Tag,Channels; public uint Rate,Bytes; public ushort Alignment,Bits,Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct WaveHeader { public IntPtr Data; public uint Length,Recorded; public IntPtr User; public uint Flags,Loops; public IntPtr Next,Reserved; }
        [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr h,uint device,ref WaveFormat fmt,IntPtr callback,IntPtr instance,uint flags);
        [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr h,IntPtr hdr,uint size);
        [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr h,IntPtr hdr,uint size);
        [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr h,IntPtr hdr,uint size);
        [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr h);
        public static string Mic(CancellationToken cancel)
        {
            const int rate=16000, bytes=rate*2*3;
            var fmt=new WaveFormat{Tag=1,Channels=1,Rate=rate,Bytes=rate*2,Alignment=2,Bits=16};
            var count=waveInGetNumDevs();
            if(count==0)return TestResults.MicOpen(0,0);
            var open=waveInOpen(out var h,uint.MaxValue,ref fmt,IntPtr.Zero,IntPtr.Zero,0);
            if(open!=0)return TestResults.MicOpen(count,open);
            IntPtr data=IntPtr.Zero,header=IntPtr.Zero;bool prepared=false;var size=(uint)Marshal.SizeOf(typeof(WaveHeader));
            try
            {
                data=Marshal.AllocHGlobal(bytes);header=Marshal.AllocHGlobal((int)size);
                Marshal.StructureToPtr(new WaveHeader{Data=data,Length=bytes},header,false);
                if(waveInPrepareHeader(h,header,size)!=0)return "Mikrofon ölçümü hazırlanamadı.";
                prepared=true;
                if(waveInAddBuffer(h,header,size)!=0||waveInStart(h)!=0)return "Mikrofon ölçümü başlatılamadı.";
                if(cancel.WaitHandle.WaitOne(3000))return "Mikrofon ölçümü iptal edildi.";
                if(waveInReset(h)!=0)return "Mikrofon ölçümü tamamlanamadı.";
                var read=(WaveHeader)Marshal.PtrToStructure(header,typeof(WaveHeader));
                int peak=0,samples=(int)Math.Min(read.Recorded,bytes)/2;
                for(int i=0;i<samples;i++)peak=Math.Max(peak,Math.Abs((int)Marshal.ReadInt16(data,i*2)));
                if(samples==0)return "Mikrofon örneği alınamadı.";
                return (peak>=328?"Mikrofon sinyali algılandı":"Belirgin mikrofon sinyali algılanmadı")+
                    " · Tepe seviye %"+(peak*100.0/32768).ToString("0.0")+" (ses kalite testi değil).";
            }
            finally
            {
                waveInReset(h);
                if(prepared)waveInUnprepareHeader(h,header,size);
                waveInClose(h);
                if(header!=IntPtr.Zero)Marshal.FreeHGlobal(header);
                if(data!=IntPtr.Zero)Marshal.FreeHGlobal(data);
            }
        }
        public static string Summary(Inventory inv)
        {
            string Count(string k)=>inv.Parts[k].Count==0?"okunamadı":inv.Parts[k].Count+" kayıt";
            return "İşlemci: "+Count("cpu")+" · GPU: "+Count("gpu")+" · RAM: "+Count("ram")+" · Anakart: "+Count("board")+"\r\n"+
                "Depolama: "+Count("disk")+" · BIOS: "+Count("bios")+" · Ekran: "+Count("display")+" · Ses: "+Count("audio")+
                "\r\nAygıt envanteri okundu. Varsa disk bilgileri ayrıntılarda; yük testi yapılmadı.";
        }
        public static string Pixels(Form owner)
        {
            Color[] colors={Color.White,Color.Black,Color.Red,Color.Lime,Color.Blue};
            string[] names={"Beyaz","Siyah","Kırmızı","Yeşil","Mavi"};
            var run=new PixelRun();
            using(var f=new Form{Text="Piksel testi",FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                Bounds=Screen.FromControl(owner).Bounds,ShowInTaskbar=false,KeyPreview=true,TopMost=true})
            {
                var l=new Label{AutoSize=true,Location=new Point(15,15),BackColor=Color.Black,ForeColor=Color.White,Padding=new Padding(6)};
                void Set(){int i=run.Shown-1; f.BackColor=colors[i];l.Text=names[i]+"  "+run.Shown+"/5   •   Boşluk / Tıkla: ileri   •   Esc: çık"; }
                void Next(){if(run.Advance())Set();else f.Close();}
                f.Controls.Add(l);Set();
                f.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)f.Close();else if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Right)Next();};
                f.Click+=(s,e)=>Next();l.Click+=(s,e)=>Next();f.ShowDialog(owner);
            }
            return run.Outcome;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace YktEkspertiz
{
    sealed class TestDialog:Form
    {
        static readonly Color Bg=Color.FromArgb(13,22,36), Card=Color.FromArgb(20,37,57), Ink=Color.FromArgb(237,247,255), Sub=Color.FromArgb(181,203,220), Mint=Color.FromArgb(125,238,195);
        readonly string[] keys=Extras.CheckLabels.Keys.ToArray();
        readonly IDictionary<string,object> instructions=Data.Map(Data.Parse(Data.ReadAsset("TestSteps.json")));
        readonly Action<string,string> set;
        readonly Func<Dictionary<string,string>> states;
        readonly Func<CancellationToken,Task<Inventory>> refresh;
        readonly Action<Inventory> acceptScan;
        readonly Dictionary<string,string> evidence;
        readonly CancellationTokenSource cancel=new CancellationTokenSource();
        readonly Label title=LabelFor(Mint,17), desc=LabelFor(Ink,11), output=LabelFor(Sub,10), current=LabelFor(Sub,10);
        readonly Button action=ButtonFor(""), second=ButtonFor(""), back=ButtonFor("← Geri"), next=ButtonFor("Atla →"), automatic=ButtonFor("Otomatik tara");
        readonly List<Button> stepButtons=new List<Button>();
        Dictionary<string,string> baseline;
        int index;
        bool busy, closed;
        string Key=>index<keys.Length?keys[index]:"";
        static Label LabelFor(Color color,float size)=>new Label{Dock=DockStyle.Fill,ForeColor=color,Font=new Font("Segoe UI",size),TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(8,0,8,0)};
        static Button ButtonFor(string text,bool primary=false)=>new RoundButton(primary){Text=text,Dock=DockStyle.Fill,Margin=new Padding(3),MinimumSize=Size.Empty,Font=new Font("Segoe UI",9)};
        static TableLayoutPanel Row(int count)
        {
            var p=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=count,RowCount=1,Margin=new Padding(0)};
            for(int i=0;i<count;i++)p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/count));
            p.RowStyles.Add(new RowStyle(SizeType.Percent,100));return p;
        }
        public TestDialog(Func<Dictionary<string,string>> states,Action<string,string> set,Func<CancellationToken,Task<Inventory>> refresh,Action<Inventory> acceptScan,Dictionary<string,string> evidence)
        {
            this.states=states;this.set=set;this.refresh=refresh;this.acceptScan=acceptScan;this.evidence=evidence;
            Text="YKT Ekspertiz | Alım testleri";StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=false;BackColor=Bg;ClientSize=new Size(680,424);MinimumSize=new Size(610,420);AutoScaleMode=AutoScaleMode.Dpi;
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=8};
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(var h in new[]{41,43,47,66,40})root.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,30));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
            var top=Row(3);var brand=LabelFor(Mint,10);brand.Text="YKT  /  ALIM TESTLERİ";
            top.Controls.Add(brand,0,0);top.SetColumnSpan(brand,2);top.Controls.Add(automatic,2,0);root.Controls.Add(top,0,0);
            string[] shortNames={"Ekran","USB","Ses / mikrofon","Ağ","Pil","Kasa"};
            var steps=Row(keys.Length);
            for(int i=0;i<keys.Length;i++)
            {
                var pos=i;var b=ButtonFor(shortNames[i]);stepButtons.Add(b);b.Click+=(s,e)=>{index=pos;Render();};steps.Controls.Add(b,i,0);
            }
            root.Controls.Add(steps,0,1);root.Controls.Add(title,0,2);root.Controls.Add(desc,0,3);
            var actions=Row(2);actions.Controls.Add(action,0,0);actions.Controls.Add(second,1,0);root.Controls.Add(actions,0,4);
            output.BackColor=Card;root.Controls.Add(output,0,5);root.Controls.Add(current,0,6);
            var nav=Row(4);
            var pass=ButtonFor("✓  Sorun görülmedi",true);var issue=ButtonFor("!  Sorun var");
            nav.Controls.Add(back,0,0);nav.Controls.Add(pass,1,0);nav.Controls.Add(issue,2,0);nav.Controls.Add(next,3,0);root.Controls.Add(nav,0,7);
            Controls.Add(root);
            back.Click+=(s,e)=>{if(index>0)index--;Render();};
            next.Click+=(s,e)=>{if(index==keys.Length)Close();else{index++;Render();}};
            void Verdict(string value){if(Key!=""){set(Key,value);index++;Render();}}
            pass.Click+=(s,e)=>Verdict("passed");issue.Click+=(s,e)=>Verdict("issue");
            automatic.Click+=async(s,e)=>await Auto();
            action.Click+=async(s,e)=>await Act(false);
            second.Click+=async(s,e)=>await Act(true);
            FormClosed+=(s,e)=>{closed=true;cancel.Cancel();if(!busy)cancel.Dispose();};
            VisibleChanged+=(s,e)=>{if(Visible)Render();};
            void Sync(){pass.Visible=issue.Visible=Key!="";pass.Enabled=issue.Enabled=!busy;}
            title.TextChanged+=(s,e)=>Sync();
            current.TextChanged+=(s,e)=>Sync();
            Render();Sync();
        }
        void Record(string key,string value){evidence[key]=TestResults.Stamp(value,DateTime.Now);}
        string Get(string k,string fallback)=>evidence.TryGetValue(k,out var v)?v:fallback;
        void Render(string progress=null)
        {
            if(closed)return;
            title.Text=Key==""?"Test özeti":(index+1)+" / "+keys.Length+"   "+Convert.ToString(Extras.CheckLabels[Key]);
            desc.Text=Key==""?"Elle işaretlediğin sonuçlar rapora eklenir. Otomatik ölçümler, fiziksel sağlamlık onayı değildir.":Data.Str(instructions,Key);
            action.Text=Key=="display"?"Renk testini aç":Key=="usb"?"1. Önce portları oku":Key=="audio"?"Test tonunu çal":Key=="network"?"Bağlantıyı oku":Key=="battery"?"Pil ve adaptörü oku":"";
            second.Text=Key=="usb"?"2. Aygıtı taktım, karşılaştır":Key=="audio"?"Mikrofonu ölç (3 sn)":"";
            action.Visible=action.Text!="";second.Visible=second.Text!="";
            action.Enabled=!busy;second.Enabled=!busy&&(Key!="usb"||baseline!=null);
            back.Enabled=!busy&&index>0;next.Enabled=!busy;automatic.Enabled=!busy;
            next.Text=Key==""?"Kapat":"Atla →";
            var st=states();
            for(int i=0;i<keys.Length;i++)
            {
                stepButtons[i].Enabled=!busy;
                stepButtons[i].AccessibleDescription=(i==index?"Seçili adım. ":"")+Extras.StatusName(st[keys[i]]);
            }
            output.Text=progress??(Key==""?Get("auto","Otomatik tarama henüz yapılmadı."):Get(Key,Get("auto-"+Key,"Henüz ölçüm yok. Uygunsa adımı dene; değilse atla.")));
            current.Text=Key==""?(st.Values.Count(v=>v=="passed")+" sorun görülmedi   /   "+st.Values.Count(v=>v=="issue")+" sorun var   /   "+st.Values.Count(v=>v=="unchecked")+" denenmedi"):
                "Elle verilen sonuç: "+Extras.StatusName(st[Key])+(busy?"   •   Ölçülüyor":"");
        }
        async Task Run(string progress,Func<Task> work)
        {
            if(busy)return;
            busy=true;Render(progress);
            try{await work();}
            catch(OperationCanceledException) when(closed){}
            catch(Exception ex){if(!closed)Record(Key==""?"auto":Key,"Ölçüm tamamlanamadı ("+ex.GetType().Name+").");}
            finally {busy=false;if(closed)cancel.Dispose();else Render();}
        }
        async Task Auto()
        {
            await Run("Donanım, ağ, USB ve pil okunuyor…",async ()=>{
                var network=Task.Run(Probe.Network);var battery=Task.Run(Probe.Battery);var usb=Task.Run(Probe.Usb);
                var batch=new Dictionary<string,string>();
                Inventory fresh=null;
                async Task Try(string key,Func<Task<string>> work)
                {
                    try{batch[key]=await work();}
                    catch(OperationCanceledException) when(cancel.IsCancellationRequested){}
                    catch(Exception ex){batch[key]="Ölçüm alınamadı ("+ex.GetType().Name+").";}
                }
                await Task.WhenAll(
                    Try("auto",async ()=>{
                        var read=await refresh(cancel.Token);
                        if(read==null||read.Count==0)throw new IOException("Donanım okunamadı.");
                        fresh=read;
                        return Probe.Summary(read);
                    }),
                    Try("network",async ()=>await network),Try("battery",async ()=>await battery),
                    Try("usb",async ()=>{var ids=await usb;return ids.Count+" USB kaydı (port sayısı değildir).";}));
                if(!closed)
                {
                    TestResults.CommitAuto(evidence,batch,cancel.Token,DateTime.Now);
                    if(fresh!=null)acceptScan(fresh);
                    index=keys.Length;
                }
            });
        }
        async Task Act(bool secondary)
        {
            var key=Key;
            await Run(key=="audio"&&secondary?"Şimdi konuş: mikrofon seviyesi 3 saniye boyunca ölçülüyor.":"Test çalışıyor…",async ()=>{
                string result="";
                if(key=="display")result=Probe.Pixels(this);
                if(key=="network")result=await Task.Run(Probe.Network);
                if(key=="battery")result=await Task.Run(Probe.Battery);
                if(key=="audio")
                {
                    if(secondary)result=await Task.Run(()=>Probe.Mic(cancel.Token));
                    else
                    {
                        await Task.Run(()=>{using(var m=new MemoryStream(Probe.Tone()))using(var p=new SoundPlayer(m))p.PlaySync();});
                        result="Test tonu gönderildi. Duyulup duyulmadığını işaretle.";
                    }
                    if(!closed)Record(secondary?"mic":"tone",result);
                    if(secondary&&evidence.ContainsKey("tone"))result="Hoparlör tonu gönderildi; duyma sonucu elle kontrol edilir.\r\n"+result;
                    if(!secondary&&evidence.TryGetValue("mic",out var mic))result+="\r\n"+mic;
                }
                if(key=="usb")
                {
                    if(!secondary)baseline=null;
                    var now=await Task.Run(Probe.Usb);
                    if(!secondary){baseline=now;result=now.Count+" USB kaydı okundu. Aygıtı tak ve karşılaştır.";}
                    else
                    {
                        result=TestResults.UsbDelta(baseline,now);
                        baseline=now;
                    }
                }
                if(!closed&&result!="")Record(key,result);
            });
        }
    }
}

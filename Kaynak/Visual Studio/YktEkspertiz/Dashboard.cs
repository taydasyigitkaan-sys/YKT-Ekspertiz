using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace YktEkspertiz
{
    sealed class Dashboard:Form
    {
        static readonly Color Bg=Color.FromArgb(13,22,36), PanelColor=Color.FromArgb(20,37,57), Field=Color.FromArgb(26,48,70);
        static readonly Color Ink=Color.FromArgb(237,247,255), Sub=Color.FromArgb(181,203,220), Mint=Color.FromArgb(125,238,195), Warn=Color.FromArgb(255,188,147);
        readonly Dictionary<string,ModelField> choices=new Dictionary<string,ModelField>();
        ClipScroll bodyScroll;
        readonly DetailReader detailBox=new DetailReader();
        Control detailLayer;
        Button copyDetail,expandDetail,openLatest;
        string mostRecentReport;
        bool detailReady,detailExpanded,recoveredHistory;
        TableLayoutPanel tableRows, detailHost;
        Panel detailStack;
        Control checklistPanel;
        readonly Dictionary<string,int> viewRows=new Dictionary<string,int>();
        readonly Dictionary<string,Control[]> rowControls=new Dictionary<string,Control[]>();
        readonly Dictionary<string,CheckField> checkFields=new Dictionary<string,CheckField>();
        readonly Dictionary<string,string> testEvidence=new Dictionary<string,string>();
        readonly TextBox checkNote=new TextBox{MaxLength=600};
        readonly string[] checkIds={"unchecked","passed","issue"};
        Button filterButton;
        bool onlyDiff;
        Tuple<Inventory,DateTime> previous;

        readonly ToolTip detailsHint=new ToolTip{AutoPopDelay=10000,InitialDelay=350,ReshowDelay=180,ShowAlways=true};
        readonly Dictionary<string,Label> observed=new Dictionary<string,Label>();
        readonly Label lastScan=new Label();
        DateTime? scanAt;
        readonly Dictionary<string,Label> verdicts=new Dictionary<string,Label>();
        readonly CancellationTokenSource life=new CancellationTokenSource();
        readonly Label status=new Label(), inventoryMetric=new Label(), catalogMetric=new Label(), diffMetric=new Label(), compatibility=new Label();
        readonly Button scan,update,save;
        Catalog catalog;
        Inventory inventory;
        bool refreshing,closing;

        public Dashboard()
        {
            Text="YKT Ekspertiz";
            Font=new Font("Segoe UI",10.5F);
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(1120,696);
            MinimumSize=new Size(825,583);
            BackColor=Bg;
            AutoScaleMode=AutoScaleMode.Dpi;
            using(var stream=typeof(Dashboard).Assembly.GetManifestResourceStream("Ykt.ico"))
            using(var icon=new Icon(stream))
                Icon=(Icon)icon.Clone();
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(15)};
            foreach(float h in new[]{91,49,61})root.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,49));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,26));
            Controls.Add(root);

            var header=new HeroBanner(Icon){Dock=DockStyle.Fill,Margin=new Padding(0,0,0,7),BackColor=PanelColor};
            root.Controls.Add(header,0,0);

            var tools=new FlowLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),WrapContents=false,Padding=new Padding(0,3,0,0)};
            scan=Btn("▶  Donanımı tara",true);update=Btn("↻  Kataloğu güncelle");save=Btn("↓  Raporu kaydet");
            save.Enabled=false;
            scan.Click+=async(s,e)=>await Scan();
            update.Click+=async(s,e)=>await RefreshCatalog();
            save.Click+=(s,e)=>Save();
            tools.Controls.AddRange(new Control[]{scan,update,save});
            var actions=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};
            actions.Controls.Add(tools);
            lastScan.Dock=DockStyle.Right;lastScan.Width=210;lastScan.TextAlign=ContentAlignment.MiddleRight;lastScan.ForeColor=Sub;
            lastScan.Text="Son tarama: —";actions.Controls.Add(lastScan);lastScan.BringToFront();
            root.Controls.Add(actions,0,1);

            var counts=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,Margin=new Padding(0,0,0,7),BackColor=Color.FromArgb(43,68,92),Padding=new Padding(1,1,0,1)};
            for(int i=0;i<3;i++)counts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
            counts.Controls.Add(Tile("✓   EŞLEŞTİ",inventoryMetric,Mint),0,0);
            counts.Controls.Add(Tile("!   FARK VAR",diffMetric,Warn),1,0);
            counts.Controls.Add(Tile("?   DOĞRULANMADI",catalogMetric,Sub),2,0);
            root.Controls.Add(counts,0,2);

            root.Controls.Add(BuildCompare(),0,3);
            var footer=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=PanelColor,Margin=new Padding(0,7,0,0),ColumnCount=4,RowCount=1};
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,177));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,134));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,127));
            var folderLabel=Txt("▣  Ekspertiz Rapor",Ink,12,true);folderLabel.Dock=DockStyle.Fill;folderLabel.Padding=new Padding(11,0,0,0);
            var detail=Txt("Son tarama, katalog ve kayıtlı raporlar",Sub,9);detail.Dock=DockStyle.Fill;detail.AutoEllipsis=true;
            var open=ExtraButton("Klasörü aç");open.Click+=(a,b)=>OpenFolder();
            openLatest=ExtraButton("Son raporu aç");openLatest.Enabled=false;
            openLatest.Click+=(a,b)=>OpenMostRecent();
            footer.Controls.Add(folderLabel,0,0);footer.Controls.Add(detail,1,0);footer.Controls.Add(openLatest,2,0);footer.Controls.Add(open,3,0);
            root.Controls.Add(footer,0,4);
            status.ForeColor=Sub;status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.TextAlign=ContentAlignment.MiddleLeft;
            root.Controls.Add(status,0,5);
            Shown+=(a,b)=>{ActiveControl=scan;bodyScroll?.ResetScroll();};
            FormClosing+=(s,e)=>{closing=true;life.Cancel();};
            FormClosed+=(s,e)=>{Icon?.Dispose();detailsHint.Dispose();};
            catalog=Catalog.Load();
            Restore();
            FindMostRecent();
            ApplyCatalog();
            SetStatus(recoveredHistory?"Son kayıt okunamadı. Önceki sağlam tarama gösteriliyor; güncel veri için yeniden tara.":
                inventory!=null?"Son kayıt yüklendi. Güncel donanım için yeniden tara.":"Hazır. Donanımı tara veya ilan parçasını listeden seç.");
        }
        static Label Txt(string s,Color color,float size=10,bool bold=false)=>new Label{Text=s,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int val,int size);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try{int on=1;if(DwmSetWindowAttribute(Handle,20,ref on,4)!=0)DwmSetWindowAttribute(Handle,19,ref on,4);}
            catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        }
        static Button Btn(string s,bool key=false)
        {
            var b=new RoundButton(key){Text=s,AutoSize=true,MinimumSize=new Size(153,37),Padding=new Padding(10,2,10,2),Margin=new Padding(0,2,8,2)};
            return b;
        }
        static Panel Tile(string name,Label val,Color accent)
        {
            var p=new Panel{BackColor=PanelColor,Dock=DockStyle.Fill,Margin=new Padding(0,0,1,0)};
            var label=Txt(name,Sub,8,true);label.AutoSize=true;label.Location=new Point(11,6);
            val.Text="—";val.ForeColor=accent;val.AutoSize=true;val.Font=new Font("Segoe UI",18,FontStyle.Bold);val.Location=new Point(10,19);
            p.Controls.AddRange(new Control[]{label,val});return p;
        }
        Control BuildCompare()
        {
            // Separate measured rows: table headers and data can never overlap.
            var host=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=PanelColor,Margin=new Padding(0),Padding=new Padding(8),ColumnCount=1,RowCount=4};
            host.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            host.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            host.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            host.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
            host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            var header=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=4,RowCount=1,BackColor=Field,Padding=new Padding(0)};
            ConfigureColumns(header);
            int h=0;
            foreach(var title in new[]{"Bileşen","İlandaki","Bu bilgisayar","Durum"})
            {
                var label=Cell(title,Ink);label.Font=new Font("Segoe UI",10.5f,FontStyle.Bold);
                header.Controls.Add(label,h++,0);
            }
            bodyScroll=new ClipScroll{Dock=DockStyle.Fill,Margin=new Padding(0)};
            var grid=new TableLayoutPanel{Dock=DockStyle.None,ColumnCount=4,AutoSize=false,CellBorderStyle=TableLayoutPanelCellBorderStyle.None};
            ConfigureColumns(grid);
            tableRows=grid;
            var slate=Color.FromArgb(18,36,54);
            var contrast=Color.FromArgb(22,43,63);
            int row=0;
            foreach(var k in new[]{"cpu","gpu","ram","disk","board","psu","case","bios","display","net","audio","usb","battery","system"})
            {
                viewRows[k]=row;
                grid.RowCount=row+1;grid.RowStyles.Add(new RowStyle(SizeType.Absolute,35));
                var bg=row%2==0?slate:contrast;
                var title=Cell(Data.Caption(k),Ink);
                title.Font=new Font("Segoe UI",10.5f,FontStyle.Bold);
                title.BackColor=bg;title.Cursor=Cursors.Hand;title.Click+=(a,b)=>ShowDetails(k);grid.Controls.Add(title,0,row);
                var fieldHost=new Panel{Dock=DockStyle.Fill,BackColor=bg,Margin=new Padding(0),Padding=new Padding(7,4,7,4)};
                if(Data.Choice.Contains(k))
                {
                    var c=new ModelField{Dock=DockStyle.Fill};
                    c.TextChanged+=(a,b)=>{if(!refreshing)UpdateComparison();};
                    choices[k]=c;fieldHost.Controls.Add(c);
                }
                else fieldHost.Controls.Add(Cell("—",Sub));
                grid.Controls.Add(fieldHost,1,row);
                var obs=Cell("—",Ink);obs.BackColor=bg;obs.Cursor=Cursors.Hand;obs.Click+=(a,b)=>ShowDetails(k);observed[k]=obs;grid.Controls.Add(obs,2,row);
                var pillHost=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=bg,Padding=new Padding(6,5,12,5)};
                var pill=new StatusBadge{Text="—",ForeColor=Sub,BackColor=Color.FromArgb(27,48,68),Dock=DockStyle.Fill,Margin=new Padding(0)};
                pillHost.Controls.Add(pill);
                verdicts[k]=pill;grid.Controls.Add(pillHost,3,row);
                rowControls[k]=grid.Controls.Cast<Control>().Where(c=>grid.GetRow(c)==row).ToArray();
                row++;
            }
            bodyScroll.SetContent(grid,viewRows.Count);
            compatibility.Text="Katalog parçalarında soket ve DDR uyumu kontrol edilir.";
            compatibility.ForeColor=Sub;compatibility.Dock=DockStyle.Fill;compatibility.TextAlign=ContentAlignment.MiddleLeft;compatibility.AutoEllipsis=true;
            detailBox.Multiline=true;detailBox.ReadOnly=true;detailBox.ScrollBars=ScrollBars.None;
            detailBox.WordWrap=true;detailBox.BorderStyle=BorderStyle.None;detailBox.BackColor=Bg;detailBox.ForeColor=Sub;
            detailBox.Dock=DockStyle.Fill;detailBox.Margin=new Padding(0,4,0,0);detailBox.TabStop=true;
            detailBox.Font=new Font("Segoe UI",9);
            detailBox.AccessibleName="Seçili parçanın ayrıntıları";
            detailBox.AccessibleDescription="Fare tekerleği veya klavyeyle kaydır. Genişlet düğmesi okuma alanını büyütür.";
            detailBox.Text="Ayrıntıları görmek için bir bileşen satırına tıkla.";
            detailHost=host;
            detailStack=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=Bg};
            checklistPanel=BuildChecklist();
            checklistPanel.Visible=false;
            var reading=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Bg,Margin=new Padding(0),ColumnCount=3,RowCount=1};
            reading.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            reading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            reading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));
            reading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,138));
            var grow=ExtraButton("Genişlet");grow.Enabled=false;
            grow.AccessibleDescription="Seçilen açıklamayı aynı panel içinde büyütür.";
            grow.Click+=(a,b)=>{
                detailExpanded=!detailExpanded;
                ApplyDetailHeight();
            };
            expandDetail=grow;
            var cp=ExtraButton("Ayrıntıyı kopyala");cp.Enabled=false;cp.Click+=(a,b)=>CopyDetail();
            copyDetail=cp;
            // Keep buttons at the top when the reading area is expanded.
            grow.Dock=cp.Dock=DockStyle.Top;
            grow.Height=cp.Height=36;
            reading.Controls.Add(detailBox,0,0);reading.Controls.Add(grow,1,0);reading.Controls.Add(cp,2,0);
            detailLayer=reading;
            detailStack.Controls.Add(checklistPanel);
            detailStack.Controls.Add(reading);
            var extras=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0)};
            extras.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            extras.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,113));
            extras.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,144));
            extras.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,137));
            extras.Controls.Add(compatibility,0,0);
            filterButton=ExtraButton("Sadece farklar");
            filterButton.Click+=(a,b)=>{onlyDiff=!onlyDiff;filterButton.Text=onlyDiff?"Tüm satırlar":"Sadece farklar";ApplyFilter(true);};
            var history=ExtraButton("Öncekiyle kıyasla");history.Click+=(a,b)=>ShowHistory();
            var checking=ExtraButton("Alım kontrolü");checking.Click+=(a,b)=>ShowChecklist(!checklistPanel.Visible);
            extras.Controls.Add(filterButton,1,0);extras.Controls.Add(history,2,0);extras.Controls.Add(checking,3,0);
            host.Controls.Add(header,0,0);host.Controls.Add(bodyScroll,0,1);host.Controls.Add(detailStack,0,2);host.Controls.Add(extras,0,3);
            return host;
        }
        static Label Cell(string value,Color color)=>new Label{Text=value,ForeColor=color,Dock=DockStyle.Fill,Padding=new Padding(8,0,3,0),Margin=new Padding(0,0,1,1),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        static void ConfigureColumns(TableLayoutPanel l)
        {
            foreach(float w in new[]{19f,29f,34f,18f})l.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,w));
        }
        static Button ExtraButton(string label)
        {
            return new RoundButton(false){Text=label,Dock=DockStyle.Fill,Font=new Font("Segoe UI",9),Margin=new Padding(2,2,2,0),MinimumSize=Size.Empty};
        }
        Control BuildChecklist()
        {
            var check=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=Bg,Margin=new Padding(0),Padding=new Padding(5,2,5,2),ColumnCount=3,RowCount=4};
            for(int i=0;i<3;i++)check.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
            check.RowStyles.Add(new RowStyle(SizeType.Absolute,31));
            check.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            check.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            check.RowStyles.Add(new RowStyle(SizeType.Absolute,25));
            var title=Cell("ALIM KONTROLÜ  /  Seçimler rapora yazılır",Mint);
            title.Font=new Font("Segoe UI",9,FontStyle.Bold);
            check.Controls.Add(title,0,0);check.SetColumnSpan(title,2);
            var diagnostics=ExtraButton("Testleri başlat");diagnostics.Click+=(a,b)=>OpenTests();check.Controls.Add(diagnostics,2,0);
            int index=0;
            foreach(var pair in Extras.CheckLabels)
            {
                int row=1+index/3,col=index%3;index++;
                var tile=new TableLayoutPanel{Dock=DockStyle.Fill,BackColor=PanelColor,Margin=new Padding(3,0,4,3),Padding=new Padding(3,0,3,0),ColumnCount=1,RowCount=2};
                tile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                tile.RowStyles.Add(new RowStyle(SizeType.Absolute,17));
                tile.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                var caption=Cell(Convert.ToString(pair.Value),Ink);
                caption.Font=new Font("Segoe UI",8.5f,FontStyle.Bold);caption.Padding=new Padding(3,0,0,0);
                tile.Controls.Add(caption,0,0);
                var field=new CheckField(Convert.ToString(pair.Value));field.Margin=new Padding(1,0,1,1);
                checkFields[pair.Key]=field;tile.Controls.Add(field,0,1);
                check.Controls.Add(tile,col,row);
            }
            var noteRow=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(3,1,4,0),ColumnCount=2,RowCount=1};
            noteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,104));
            noteRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            noteRow.Controls.Add(Cell("Alıcı notu",Sub),0,0);
            checkNote.Dock=DockStyle.Fill;checkNote.BackColor=Field;checkNote.ForeColor=Ink;checkNote.BorderStyle=BorderStyle.FixedSingle;checkNote.AccessibleName="Alıcı notu";
            noteRow.Controls.Add(checkNote,1,0);check.Controls.Add(noteRow,0,3);check.SetColumnSpan(noteRow,3);
            return check;
        }
        Dictionary<string,string> Checklist()=>checkFields.ToDictionary(x=>x.Key,x=>checkIds[Math.Max(0,x.Value.SelectedIndex)]);
        void ShowChecklist(bool show)
        {
            checklistPanel.Visible=show;
            detailLayer.Visible=!show;
            if(show)checklistPanel.BringToFront();else detailLayer.BringToFront();
            ApplyDetailHeight();
        }
        void ApplyDetailHeight()
        {
            detailHost.RowStyles[2].Height=checklistPanel.Visible?151:detailExpanded&&detailReady?142:48;
            if(expandDetail!=null)expandDetail.Text=detailExpanded&&detailReady?"Daralt":"Genişlet";
        }
        void DisplayDetail(string text,bool ready)
        {
            detailBox.Text=text;
            detailBox.ResetPosition();
            SetDetailReady(ready);
        }
        void ShowHistory()
        {
            ShowChecklist(false);
            if(inventory==null||previous==null)
            {
                DisplayDetail("Önceki tarama yok. İkinci taramadan sonra işlemci, GPU, RAM, disk ve anakart kıyaslanır.",false);
                return;
            }
            detailExpanded=true;
            var rows=Extras.Compare(previous.Item1,inventory);
            DisplayDetail("Önceki tarama: "+previous.Item2.ToLocalTime().ToString("dd.MM.yyyy HH:mm")
                +" → Son tarama: "+scanAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm")+Environment.NewLine+
                (rows.Count==0?"Karşılaştırılabilen parçalarda değişiklik yok.":string.Join(Environment.NewLine,rows)),true);
        }
        static bool IsDifference(string s)=>s.Contains("farklı")||s.Contains("görünmüyor");
        void ApplyFilter(bool feedback)
        {
            if(tableRows==null)return;
            int visible=0;
            tableRows.SuspendLayout();
            foreach(var k in viewRows)
            {
                bool show=!onlyDiff||(Data.Choice.Contains(k.Key)&&IsDifference(StatusFor(k.Key)));
                tableRows.RowStyles[k.Value].Height=show?35:0;
                foreach(var control in rowControls[k.Key])control.Visible=show;
                if(show)visible++;
            }
            tableRows.ResumeLayout(true);
            bodyScroll?.UpdateRows(visible);
            if(feedback)bodyScroll?.ResetScroll();
            if(feedback)SetStatus(onlyDiff?(visible==0?"Gösterilecek ilan farkı yok.":"Sadece "+visible+" ilan farkı gösteriliyor."):"Tüm bileşenler gösteriliyor.");
        }
        void SetDetailReady(bool ready)
        {
            detailReady=ready;
            if(copyDetail!=null)copyDetail.Enabled=ready;
            if(expandDetail!=null)expandDetail.Enabled=ready;
            ApplyDetailHeight();
        }
        void CopyDetail()
        {
            if(!detailReady||string.IsNullOrWhiteSpace(detailBox.Text))return;
            try{Clipboard.SetText(detailBox.Text);SetStatus("Ayrıntılar panoya kopyalandı.");}
            catch(System.Runtime.InteropServices.ExternalException){SetStatus("Pano şu an meşgul. Bir daha dene.");}
        }
        void FindMostRecent()
        {
            try
            {
                mostRecentReport=Directory.Exists(ReportStore.Folder)
                    ? Directory.EnumerateFiles(ReportStore.Folder,"YKT_Rapor_*.txt",SearchOption.TopDirectoryOnly)
                       .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault():null;
                openLatest.Enabled=mostRecentReport!=null;
            }
            catch(IOException){openLatest.Enabled=false;}
            catch(UnauthorizedAccessException){openLatest.Enabled=false;}
        }
        void OpenMostRecent()
        {
            if(mostRecentReport==null||!File.Exists(mostRecentReport)){FindMostRecent();if(mostRecentReport==null){SetStatus("Açılacak rapor yok.");return;}}
            try{Process.Start(new ProcessStartInfo(mostRecentReport){UseShellExecute=true});}
            catch(Exception e){SetStatus("Rapor açılamadı: "+e.Message);}
        }
        void ShowDetails(string k)
        {
            ShowChecklist(false);
            if(inventory==null){DisplayDetail("Ayrıntıları görmek için önce donanımı tara.",false);return;}
            var rows=inventory.Parts[k];
            DisplayDetail(Data.Caption(k)+Environment.NewLine+
                (rows.Count==0?"Windows bu bilgiyi bildirmedi.":string.Join(Environment.NewLine,rows.Select(r=>Data.Join(r.Item1,r.Item2)))),true);
        }
        string ShortObserved(string k)
        {
            var rows=inventory.Parts[k];
            if(rows.Count==0)return "Okunamadı";
            if(k=="ram"&&inventory.RamTotal>0)
                return Data.Join(Data.Unit(inventory.RamTotal,"GB")+(inventory.HasInstalledRamTotal?"":" kullanılabilir"),string.Join(" / ",inventory.RamTypes),
                    rows[0].Item1=="Kullanılabilir toplam"?"":rows.Count+" modül");
            if(k=="disk"&&rows.Count>1)
            {
                double total=inventory.DiskSizes.Sum(x=>x.Item1);
                return Data.Join(rows.Count+" disk",total>=1000?Data.Unit(total/1000,"TB toplam"):Data.Unit(total,"GB toplam"),"Ayrıntıları gör");
            }
            if(k=="cpu")return Regex.Replace(Regex.Replace(rows[0].Item1,@"^\d+(st|nd|rd|th)\s+Gen\s+","",RegexOptions.IgnoreCase),@"\((R|TM)\)","",RegexOptions.IgnoreCase).Trim();
            if(k=="gpu"||k=="board")return rows[0].Item1+(rows.Count>1?" +"+(rows.Count-1):"");
            return Data.Join(rows[0].Item1,rows[0].Item2)+(rows.Count>1?" +"+(rows.Count-1):"");
        }
        void RenderInventory()
        {
            if(inventory==null)return;
            foreach(var k in Data.Keys)
            {
                var rows=inventory.Parts[k];
                observed[k].Text=ShortObserved(k);
                detailsHint.SetToolTip(observed[k],rows.Count==0?"Windows bu bilgiyi bildirmedi.":string.Join(Environment.NewLine,rows.Select(r=>Data.Join(r.Item1,r.Item2))));
                if(!Data.Choice.Contains(k))
                {
                    verdicts[k].Text=rows.Count==0?"Okunamadı":"Okundu";
                    verdicts[k].ForeColor=rows.Count==0?Sub:Mint;
                }
            }
            lastScan.Text=scanAt.HasValue?"Son tarama: "+scanAt.Value.ToLocalTime().ToString("dd.MM HH:mm"):"Son tarama: —";
            DisplayDetail("Ayrıntıları görmek için bileşenin veya okunan modelin üstüne tıkla.",false);
        }
        void Restore()
        {
            try
            {
                var history=ReportStore.LoadHistory();
                var scan=history.Item1;previous=history.Item2;recoveredHistory=history.Item3;
                if(scan!=null){inventory=scan.Item1;scanAt=scan.Item2;RenderInventory();save.Enabled=true;}
            }
            catch(Exception){}
            try
            {
                refreshing=true;
                foreach(var row in ReportStore.LoadSelection())
                    if(choices.ContainsKey(row.Key))choices[row.Key].Text=row.Value;
            }
            catch(Exception){}
            finally{refreshing=false;}
            try
            {
                var check=Extras.LoadChecklist();checkNote.Text=check.Item2;
                foreach(var pair in check.Item1)if(checkFields.TryGetValue(pair.Key,out var field))field.SelectedIndex=Math.Max(0,Array.IndexOf(checkIds,pair.Value));
            }
            catch(Exception){}
        }
        void OpenFolder()
        {
            try{Process.Start(new ProcessStartInfo(ReportStore.Ensure()){UseShellExecute=true});}
            catch(Exception e){SetStatus("Klasör açılamadı: "+e.Message);}
        }
        void SetStatus(string s)=>status.Text=s;
        void ApplyCatalog()
        {
            refreshing=true;
            try
            {
                foreach(var k in Data.Choice)
                {
                    var cmb=choices[k];var current=cmb.Text;
                    var names=catalog.Models(k);
                    if(inventory!=null)names=names.Concat(inventory.Parts[k].Select(x=>x.Item1));
                    cmb.SetOptions(names);
                    cmb.Text=current;
                }
    
            }
            finally{refreshing=false;}
            UpdateComparison();
        }
        void OpenTests()
        {
            if(!scan.Enabled){SetStatus("Açık tarama bitince testleri başlat.");return;}
            using(var tests=new TestDialog(Checklist,(k,state)=>checkFields[k].SelectedIndex=Array.IndexOf(checkIds,state),
                Inventory.ScanAsync,ApplyScan,testEvidence))tests.ShowDialog(this);
        }
        async Task<Inventory> Scan(CancellationToken cancellation=default)
        {
            scan.Enabled=false;SetStatus("Windows donanım bilgileri okunuyor…");
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(life.Token,cancellation);
            try
            {
                var data=await Inventory.ScanAsync(linked.Token);
                linked.Token.ThrowIfCancellationRequested();
                if(closing)throw new OperationCanceledException();
                if(data.Count==0)throw new InvalidDataException("Windows hiçbir donanım bilgisi döndürmedi.");
                ApplyScan(data);
                return data;
            }
            catch(OperationCanceledException) when(linked.IsCancellationRequested){if(!closing)SetStatus("Tarama iptal edildi; önceki kayıt korundu.");return null;}
            catch(Exception e){if(!closing)SetStatus("Tarama tamamlanamadı: "+e.Message);return null;}
            finally{if(!closing)scan.Enabled=true;}
        }
        void ApplyScan(Inventory data)
        {
            if(data.Count==0)throw new InvalidDataException("Windows hiçbir donanım bilgisi döndürmedi.");
            inventory=data;scanAt=DateTime.UtcNow;recoveredHistory=false;
            RenderInventory();ApplyCatalog();save.Enabled=true;
            try
            {
                ReportStore.SaveScan(data,scanAt.Value);
                previous=ReportStore.LoadScan(true);
                SetStatus("Son tarama Ekspertiz Rapor klasörüne kaydedildi.");
            }
            catch(Exception e){SetStatus("Tarama okundu ancak klasöre kaydedilemedi: "+e.Message);}
        }
        async Task RefreshCatalog()
        {
            update.Enabled=false;SetStatus("Açık parça kataloğu indiriliyor…");
            try
            {
                var result=await Catalog.FetchAsync(life.Token);
                if(closing)return;
                Catalog.Commit(result.Item2);catalog=result.Item1;ApplyCatalog();
                SetStatus("Katalog güncellendi.");
            }
            catch(Exception e){if(!closing)SetStatus("Güncelleme yapılamadı; önceki liste korundu: "+e.Message);}
            finally{if(!closing)update.Enabled=true;}
        }
        string StatusFor(string k)
        {
            var selected=choices[k].Text;
            return inventory==null?"Önce tara":inventory.Verdict(k,selected,catalog.Match(k,selected));
        }
        List<string> Compatibility()
        {
            var r=new List<string>();
            void Check(string from,string f,string to,string t,string caption)
            {
                var a=Data.Str(catalog.Match(from,choices[from].Text),f);
                var b=Data.Str(catalog.Match(to,choices[to].Text),t);
                if(a!=""&&b!="")r.Add(caption+": "+a+(Data.Clean(a)==Data.Clean(b)?" = ":" ≠ ")+b);
            }
            Check("cpu","socket","board","socket","Soket");
            Check("ram","ram_type","board","ram_type","RAM türü");
            return r;
        }
        void UpdateComparison()
        {
            if(catalog==null)return;
            int diff=0,match=0,unknown=0;
            foreach(var k in Data.Choice)
            {
                string text=StatusFor(k);
                bool mismatch=IsDifference(text);
                var pill=verdicts[k];bool equal=text=="Model uyumlu"||text=="Kapasite / DDR uyumlu"||text=="Kapasite uyumlu"||text=="DDR uyumlu";
                pill.Text=text=="Önce tara"?"—":text=="İlan boş"?"İlan seç":mismatch?"!  Fark var":equal?(text=="Kapasite uyumlu"||text=="DDR uyumlu"?text:"✓  Eşleşti"):text;
                pill.ForeColor=mismatch?Warn:equal?Mint:Sub;
                pill.BackColor=mismatch?Color.FromArgb(91,63,35):equal?Color.FromArgb(20,67,64):Color.FromArgb(27,48,68);
                if(mismatch)diff++;
                else if(equal)match++;
                else if(inventory!=null&&(!string.IsNullOrWhiteSpace(choices[k].Text)||text=="Okunamadı"))unknown++;
            }
            bool compared=inventory!=null&&choices.Values.Any(x=>!string.IsNullOrWhiteSpace(x.Text));
            diffMetric.Text=compared?diff.ToString():"—";
            inventoryMetric.Text=compared?match.ToString():"—";
            catalogMetric.Text=compared?unknown.ToString():"—";
            var checks=Compatibility();
            compatibility.Text=checks.Count>0?string.Join("    |    ",checks):"Katalog parçalarıyla soket ve RAM türünü kontrol et.";
            compatibility.ForeColor=checks.Any(x=>x.Contains("≠"))?Warn:Sub;
            ApplyFilter(onlyDiff);

        }
        string MakeReport()
        {
            var r=new StringBuilder("YKT Ekspertiz v0.6.11\r\n");
            if(scanAt.HasValue)r.AppendLine("Son donanım taraması: "+scanAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
            if(recoveredHistory)r.AppendLine("Kaynak: son kayıt okunamadı; önceki sağlam tarama gösteriliyor.");
            r.AppendLine("Rapor zamanı: "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).AppendLine().AppendLine("İLAN KARŞILAŞTIRMASI");
            foreach(var k in Data.Choice)r.AppendLine(Data.Caption(k)+" | "+choices[k].Text+" | "+StatusFor(k));
            foreach(var check in Compatibility())r.AppendLine(check);
            r.AppendLine().AppendLine("DONANIM");
            foreach(var k in Data.Keys)
            {
                r.AppendLine(Data.Caption(k)+":");
                if(k=="ram"&&inventory.RamTotal>0&&!inventory.HasInstalledRamTotal)
                    r.AppendLine("  "+Data.Unit(inventory.RamTotal,"GB")+" kullanılabilir; takılı toplam doğrulanamadı.");
                var rows=inventory.Parts[k];
                if(rows.Count==0)r.AppendLine("  Okunamadı");
                foreach(var x in rows)r.AppendLine("  "+Data.Join(x.Item1,x.Item2));
            }
            if(previous!=null)
            {
                var lines=Extras.Compare(previous.Item1,inventory);
                r.AppendLine().AppendLine("ÖNCEKİ TARAMAYLA KIYAS");
                r.AppendLine("Önceki tarama: "+previous.Item2.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
                if(lines.Count==0)r.AppendLine("Karşılaştırılabilen parçalarda değişiklik yok.");
                else foreach(var line in lines)r.AppendLine(line);
            }
            r.AppendLine().AppendLine("ALIM KONTROLÜ · Elle işaretlenen sonuçlar");
            foreach(var check in Checklist())r.AppendLine(Convert.ToString(Extras.CheckLabels[check.Key])+": "+Extras.StatusName(check.Value));
            TestResults.AppendReport(r,testEvidence);
            if(!string.IsNullOrWhiteSpace(checkNote.Text))r.AppendLine("Alıcı notu: "+checkNote.Text.Trim());
            r.AppendLine().AppendLine("Ön kontrol. Eşleşme donanım sağlığı veya tam uyum garantisi değildir.");
            return r.ToString();
        }
        void Save()
        {
            if(inventory==null)return;
            try
            {
                Extras.SaveChecklist(Checklist(),checkNote.Text);
                ReportStore.SaveSelection(choices.ToDictionary(x=>x.Key,x=>x.Value.Text.Trim()));
                var path=Data.SaveReport(MakeReport());
                SetStatus("Ekspertiz Rapor klasörüne kaydedildi: "+Path.GetFileName(path));
                mostRecentReport=path;
                openLatest.Enabled=true;
            }
            catch(Exception e){MessageBox.Show(this,"Ekspertiz Rapor klasörüne yazılamadı. Başka yere kayıt yapılmadı.\r\n"+e.Message,"Rapor kaydedilemedi",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
    }
}

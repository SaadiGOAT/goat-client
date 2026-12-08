using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Collections.Generic;

sealed class Launcher : Form {
    readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    readonly string profileRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GOAT Client","Source Preview");
    readonly ComboBox profiles = new ComboBox();
    readonly TextBox report = new TextBox();
    readonly Label launchPhase = new Label();
    Button detailsButton;
    readonly string[] names = {"Survival", "Practice", "Performance"};
    readonly Dictionary<string,object> index;
    public Launcher() {
        Text = "GOAT Launcher / Monochrome Preview";
        DoubleBuffered=true; ResizeRedraw=true; StartPosition=FormStartPosition.CenterScreen;
        ClientSize = new Size(826,547);
        MinimumSize = new Size(822,585);
        BackColor = Color.FromArgb(14,14,15); ForeColor = Color.White;
        Font = new Font("Segoe UI",10);
        using(var archive = ZipFile.OpenRead(Path.Combine(root,"GOAT-1.21.11.mrpack")))
        using(var stream = new StreamReader(archive.GetEntry("modrinth.index.json").Open()))
            index = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(stream.ReadToEnd());
        MakeLabel("Let's play.", 37, Color.White, 50, 109);
        MakeLabel("MINECRAFT JAVA   /   1.21.11   /   FABRIC", 9, Color.Silver, 55, 83);
        MakeLabel("Choose a profile, then check that it's ready to launch.", 11, Color.Silver, 55, 181);
        MakeLabel("PROFILE", 9, Color.White, 55, 245);
        profiles.SetBounds(55,271,235,35);
        profiles.DropDownStyle=ComboBoxStyle.DropDownList;
        profiles.FlatStyle=FlatStyle.Flat; profiles.BackColor=Color.FromArgb(34,34,37); profiles.ForeColor=Color.White;
        profiles.Items.AddRange(names); Controls.Add(profiles);
        var readiness=AddButton("Check Play readiness",313,265,delegate { StartJob(false,true); });
        readiness.Size=new Size(226,42); readiness.BackColor=Color.White; readiness.ForeColor=Color.FromArgb(16,16,17);
        readiness.FlatAppearance.MouseOverBackColor=Color.FromArgb(220,220,222);
        readiness.FlatAppearance.MouseDownBackColor=Color.FromArgb(196,196,199);
        MakeLabel("Direct Play is locked until official sign-in is available.", 10, Color.Silver, 55, 329);

        launchPhase.SetBounds(29,385,765,26);launchPhase.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        launchPhase.Font=new Font("Segoe UI Semibold",11);launchPhase.ForeColor=Color.White;
        launchPhase.Text="Choose a profile";Controls.Add(launchPhase);

        var prepare=AddButton("Prepare profile",29,423,Prepare);
        var audit=AddButton("Check files",180,423,delegate { StartJob(false); });
        var repair=AddButton("Repair profile",331,423,delegate { StartJob(true); });
        AddButton("Open folder",482,423,delegate { if(!Directory.Exists(Profile))throw new IOException("Prepare this profile first.");Process.Start("explorer.exe","\""+Profile+"\"");});
        cancelButton=AddButton("Cancel check",633,423,delegate { if(job!=null)job.Cancel(); cancelButton.Enabled=false; });
        cancelButton.Enabled=false;

        detailsButton=AddButton("Show details",29,478,delegate { SetDetails(!report.Visible); });
        var export=AddButton("Export modpack",331,478,Export);
        foreach(var tool in new[]{detailsButton,export}) {
            tool.BackColor=BackColor; tool.FlatAppearance.BorderColor=Color.FromArgb(43,43,46);
        }

        report.SetBounds(29,535,768,164);report.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        report.ReadOnly=true; report.Multiline=true;report.ScrollBars=ScrollBars.Vertical;
        report.BorderStyle=BorderStyle.None; report.BackColor=Color.FromArgb(25,25,27);report.ForeColor=Color.Gainsboro;
        report.Font=new Font("Consolas",10); report.TabStop=false;
        report.AccessibleName="Diagnostics report";
        Controls.Add(report); report.Visible=false;
        MakeLabel("G O A T   /   L A U N C H E R", 11, Color.White, 91, 23);
        var tag=MakeLabel("DESKTOP  /  PRIVATE TEST", 9, Color.Silver, 624, 26);
        tag.Anchor=AnchorStyles.Top|AnchorStyles.Right;

        FormClosing+=delegate(object sender,FormClosingEventArgs e) {
            if(job!=null){ e.Cancel=true; closeAfterJob=true; job.Cancel(); }
        };
        profiles.SelectedIndexChanged+=delegate { RefreshReport(); };profiles.SelectedIndex=0;
    }
    Button cancelButton;
    System.Threading.CancellationTokenSource job;
    bool closeAfterJob;

    async void StartJob(bool repair, bool readiness=false) {
        if(job!=null)return; SetDetails(true);
        string profile=Profile, name=names[profiles.SelectedIndex];
        job=new System.Threading.CancellationTokenSource();
        var token=job.Token;
        profiles.Enabled=false;
        foreach(Button button in Controls.OfType<Button>())button.Enabled=(button==cancelButton);
        try {
            launchPhase.Text=readiness?"GOAT STARTUP  /  Checking Java":"GOAT  /  Checking game files";
            report.Text="Checking game files for "+name+"...";
            string details="";
            if(readiness) {
                details="Profile: "+name+Environment.NewLine+"Account: official Microsoft sign-in and ownership verification pending."+Environment.NewLine+
                    "Direct launch: pending. Fabric files are included in the setup check."+Environment.NewLine;
                report.Text=details+"Checking Java...";
                try { details+=await System.Threading.Tasks.Task.Run(() => JavaReadiness.Check(token))+Environment.NewLine; }
                catch(System.ComponentModel.Win32Exception) { details+="Java: Windows could not start the runtime probe."+Environment.NewLine; }
                launchPhase.Text="GOAT STARTUP  /  Checking game files";
                report.Text=details+"Checking game files...";
            }
            int pending=-1;
            string summary=await System.Threading.Tasks.Task.Run(() => GameAudit.Run(root,profile,token,out pending));
            token.ThrowIfCancellationRequested();
            if(readiness && pending==0) {
                launchPhase.Text="GOAT STARTUP  /  Checking Windows game libraries";
                details+=await System.Threading.Tasks.Task.Run(()=>GameLaunchLayout.Check(root,profile,token))+Environment.NewLine;
            }
            launchPhase.Text="GOAT  /  Checking installed mods";
            string mods=await System.Threading.Tasks.Task.Run(() => String.Join(Environment.NewLine, ModStatus(profile,true,token)));
            token.ThrowIfCancellationRequested();
            report.Text=details+summary+Environment.NewLine+mods;
            launchPhase.Text=readiness?"GOAT STARTUP  /  Sign-in and launch setup pending":"GOAT  /  File check finished";
            if(!repair || pending<0)return;
            if(!Directory.Exists(profile)){ report.AppendText(Environment.NewLine+"Prepare this profile first."); return; }
            if(MessageBox.Show(this,summary+Environment.NewLine+"Repair Minecraft and Fabric files and prepare the Windows libraries for "+name+"?", "Repair profile",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            launchPhase.Text="GOAT  /  Repair in progress";
            report.Text="Repairing "+name+"...";
            if(pending>0)await System.Threading.Tasks.Task.Run(() => GameRepair.Run(root,profileRoot,name,token,(done,total) => {
                if(done==1 || done%32==0 || done==total)
                    Invoke(new Action(delegate { report.Text=String.Format("{0}: {1:N0} of {2:N0} game files verified.",name,done,total); }));
            }));
            launchPhase.Text="GOAT STARTUP  /  Preparing Windows game libraries";
            string launchLayout=await System.Threading.Tasks.Task.Run(() => GameLaunchLayout.Check(root,profile,token,true));
            report.AppendText(Environment.NewLine+launchLayout);
            launchPhase.Text="GOAT  /  Repair complete";
            report.AppendText(Environment.NewLine+"Game file repair complete.");
        } catch(Exception ex) {
            launchPhase.Text=token.IsCancellationRequested?"GOAT  /  Check cancelled":"GOAT  /  Check stopped";
            report.AppendText(Environment.NewLine+(token.IsCancellationRequested?"Cancelled. Verified files are retained.":"Operation stopped: "+ex.Message));
        } finally {
            job.Dispose(); job=null;
            profiles.Enabled=true;
            foreach(Button button in Controls.OfType<Button>())button.Enabled=(button!=cancelButton);
            if(closeAfterJob)Close();
        }
    }
    Label MakeLabel(string caption, float size, Color color, int x,int y) {
        var label=new Label{Text=caption, AutoSize=true, BackColor=Color.Transparent, ForeColor=color,
            Font=new Font(size>=11?"Segoe UI Semibold":"Segoe UI",size),Location=new Point(x,y)};
        Controls.Add(label);
        return label;
    }
    void SetDetails(bool visible) {
        report.Visible=visible;
        detailsButton.Text=visible?"Hide details":"Show details";
        if(visible && WindowState==FormWindowState.Normal && ClientSize.Height<727)
            ClientSize=new Size(ClientSize.Width,727);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int width=Math.Max(760,ClientSize.Width);
        using(var surface=new SolidBrush(Color.FromArgb(22,22,24))) g.FillRectangle(surface,29,65,width-58,300);
        using(var line=new Pen(Color.FromArgb(49,49,52))){
            g.DrawRectangle(line,29,65,width-59,300);
            g.DrawLine(line,55,224,width-55,224);
            g.DrawLine(line,29,469,width-29,469);
        }
        using(var motif=new Pen(Color.FromArgb(38,38,41),1.5f)) {
            var p=new Point(width-144,151);
            g.DrawPolygon(motif,new[]{new Point(p.X-90,p.Y-58),new Point(p.X-32,p.Y-34),new Point(p.X,p.Y-9),
                new Point(p.X+32,p.Y-34),new Point(p.X+90,p.Y-58),new Point(p.X+57,p.Y-12),new Point(p.X+33,p.Y+13),
                new Point(p.X+18,p.Y+22),new Point(p.X,p.Y+48),new Point(p.X-18,p.Y+22),new Point(p.X-33,p.Y+13),new Point(p.X-57,p.Y-12)});
            g.DrawLine(motif,p.X-32,p.Y-34,p.X-18,p.Y+22);
            g.DrawLine(motif,p.X+32,p.Y-34,p.X+18,p.Y+22);
        }
        g.TranslateTransform(29,15);
        using(var mark=new SolidBrush(Color.White))g.FillPolygon(mark,new Point[]{new Point(0,3),new Point(15,7),
            new Point(21,15),new Point(32,15),new Point(39,7),new Point(53,3),new Point(44,16),new Point(35,23),
            new Point(30,31),new Point(23,31),new Point(18,23),new Point(9,16)});
        using(var cuts=new SolidBrush(BackColor)) {
            g.FillPolygon(cuts,new[]{new Point(15,16),new Point(24,18),new Point(23,24)});
            g.FillPolygon(cuts,new[]{new Point(38,16),new Point(29,18),new Point(30,24)});
        }
        g.ResetTransform();
    }
    Button AddButton(string title,int x,int y,Action action){
        var b=new Button {Text=title,BackColor=Color.FromArgb(27,27,30),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,
            UseVisualStyleBackColor=false, Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=Color.FromArgb(60,60,65);
        b.FlatAppearance.MouseOverBackColor=Color.FromArgb(47,47,51);
        b.FlatAppearance.MouseDownBackColor=Color.FromArgb(63,63,68);
        b.SetBounds(x,y,140,38);
        b.Click+=delegate {try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}};Controls.Add(b);return b;
    }

    string Profile {get{return Path.Combine(profileRoot,"profiles",names[profiles.SelectedIndex]);}}
    void Prepare(){
        foreach(string sub in new[]{"mods","resourcepacks","saves","config"})Directory.CreateDirectory(Path.Combine(Profile,sub));
        RefreshReport();
    }
    void Export(){using(var dialog=new SaveFileDialog {FileName="GOAT-1.21.11.mrpack",Filter="Modrinth pack|*.mrpack"}){
        if(dialog.ShowDialog(this)==DialogResult.OK)File.Copy(Path.Combine(root,"GOAT-1.21.11.mrpack"),dialog.FileName,true);
    }}
    void RefreshReport(){
        var lines=new List<string>{"Profile: "+Profile,"Folders: "+(new[]{"mods","resourcepacks","saves","config"}.All(s=>Directory.Exists(Path.Combine(Profile,s)))?"prepared":"needs preparation"),""};
        var deps=(Dictionary<string,object>)index["dependencies"];lines.Add("Target: Minecraft "+deps["minecraft"]+" / Fabric Loader "+deps["fabric-loader"]);
        lines.AddRange(ModStatus(Profile,false,System.Threading.CancellationToken.None));
        lines.Add("");
        lines.Add("Check files verifies the game and pinned mods on demand. Sign-in and direct Play are not available yet.");
        launchPhase.Text=names[profiles.SelectedIndex]+"  /  "+(lines[1].EndsWith("prepared")?"Profile folders ready":"Profile setup needed");
        report.Lines=lines.ToArray();
    }
    IEnumerable<string> ModStatus(string profile, bool verify, System.Threading.CancellationToken token) {
        foreach(Dictionary<string,object> file in (System.Collections.IEnumerable)index["files"]){
            token.ThrowIfCancellationRequested();
            string name=Path.GetFileName((string)file["path"]), path=Path.Combine(profile,"mods",name);
            if(!File.Exists(path)){yield return name+"   missing"; continue;}
            if(!verify){yield return name+"   present (not verified)"; continue;}
            string status;
            try {
                if(new[]{Path.Combine(profileRoot,"profiles"),profile,Path.Combine(profile,"mods"),path}.Any(
                    part => (File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0))
                    status="linked file or folder (not verified)";
                else {
                    using(var sha=SHA512.Create())
                    using(var stream=File.OpenRead(path)){
                        string actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
                        status=actual.Equals((string)((Dictionary<string,object>)file["hashes"])["sha512"],StringComparison.OrdinalIgnoreCase)
                            ?"checksum verified":"checksum mismatch";
                    }
                }
            } catch(IOException) { status="unreadable (not verified)"; }
            catch(UnauthorizedAccessException) { status="access denied (not verified)"; }
            token.ThrowIfCancellationRequested();
            yield return name+"   "+status;
        }
    }
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var app=new Launcher()){
            if(args.SequenceEqual(new[]{"--check-profile"})){app.Prepare();return app.report.Text.Contains("Folders: prepared")?0:1;}
            if(args.SequenceEqual(new[]{"--check-layout"})){
                foreach(var control in app.Controls.OfType<Button>())
                    if(control.Right>app.ClientSize.Width || control.Bottom>app.ClientSize.Height) return 2;
                if(app.detailsButton.Text!="Show details" || app.report.Text.IndexOf("direct Play are not available",StringComparison.Ordinal)<0)return 3;
                if(app.Controls.OfType<Button>().Count()!=8 || app.cancelButton.Enabled)return 4;
                return 0;
            }
            Application.Run(app); return 0;
        }
    }
}
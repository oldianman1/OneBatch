using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClipBatch {
    public static class Program {
        [STAThread] public static void Main() {
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Brand.Name,"settings.json");
            var app=new Application();
            var view=new MainView(Preferences.Load(path),path);
            app.Run(view.Window);
        }
    }

    public partial class MainView {
        public readonly Window Window;
        readonly Preferences prefs;
        readonly string settingsPath;
        readonly DispatcherTimer pulse=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
        readonly Stopwatch elapsed=new Stopwatch();
        readonly DataGrid table;
        CancellationTokenSource stop;
        QueueList queue;
        string lastFolder="", toolPath="";
        bool updating, working, scanning, closing;
        int total;
        Device? selected;

        T Find<T>(string name) { return (T)Window.FindName(name); }
        Button Btn(string name) { return Find<Button>(name); }
        ComboBox Box(string name) { return Find<ComboBox>(name); }
        TextBlock Label(string name) { return Find<TextBlock>(name); }
        string Txt(string zh,string en) { return L.T(zh,en); }

        public MainView(Preferences config,string path) {
            prefs=config;
            settingsPath=path;
            L.English=config.English;
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window=(Window)XamlReader.Load(stream);
            table=Find<DataGrid>("Queue");
            toolPath=Preferences.FindTools(config.Tools);
            Translate();
            Wire();
            pulse.Tick+=delegate { UpdateProgress(); };
        }

        void Wire() {
            Btn("Lang").Click+=delegate {
                L.English=prefs.English=!L.English;
                Translate();
                if (queue!=null) { table.Items.Refresh(); SetCount(); }
                if (lastFolder!="") Hint(lastFolder);
                Save();
            };
            Btn("Tools").Click+=delegate { SelectTools(); };
            Btn("SourcePick").Click+=delegate { Pick(true); };
            Btn("DestinationPick").Click+=delegate { Pick(false); };
            Btn("Open").Click+=delegate { ShowOutput(); };
            Btn("Groups").Click+=delegate { ShowGroups(); };
            Btn("Save").Click+=delegate { SavePreset(); };
            Btn("Scan").Click+=async delegate { await Process(false); };
            Btn("Go").Click+=async delegate {
                if (working || scanning) { Cancel(); return; }
                if (toolPath=="") { SelectTools(); return; }
                await Process(true);
            };
            Box("Scope").SelectionChanged+=async delegate {
                if (updating || Box("Scope").SelectedIndex<0) return;
                prefs.Scope=Box("Scope").SelectedIndex;
                await Changed();
            };
            Box("Presets").SelectionChanged+=async delegate {
                int i=Box("Presets").SelectedIndex;
                if (updating || i<0 || i>prefs.Presets.Count) return;
                prefs.Current=i==0 ? new Preset() : prefs.Presets[i-1].Copy();
                updating=true;
                FillFormat();
                updating=false;
                await Changed();
            };
            foreach (string id in new[]{"Codec","Quality","Size","Audio","Device","Workers"}) {
                Box(id).SelectionChanged+=async delegate {
                    if (updating) return;
                    prefs.Current=new Preset {
                        Hevc=Box("Codec").SelectedIndex==1, Size=Box("Size").SelectedIndex,
                        Quality=Box("Quality").SelectedIndex, SampleRate=Box("Audio").SelectedIndex==0?48000:44100,
                        Parallelism=Box("Workers").SelectedIndex+1, Device=(Device)Box("Device").SelectedIndex
                    };
                    updating=true;
                    FillPresets();
                    updating=false;
                    await Changed();
                };
            }
            Window.Loaded+=async delegate {
                if (settingsPath!=null && Ready()) await Process(false);
            };
            Window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                if (working || scanning) { e.Cancel=true; closing=true; Cancel(); }
                else { pulse.Stop(); Save(); }
            };
        }

        void Cancel() {
            if (stop==null) return;
            Btn("Go").IsEnabled=false;
            Hint(Txt("正在停止，已核验的成片会保留。","Stopping. Verified files will be kept."));
            stop.Cancel();
        }
        void Fill(string id,string[] choices,int index) {
            Box(id).ItemsSource=choices;
            Box(id).SelectedIndex=index;
        }
        void FillPresets() {
            var p=prefs.Current;
            bool standard=p.Key==new Preset().Key && p.Parallelism==2;
            var items=new[]{Txt("默认预设","Default")}.Concat(prefs.Presets.Select(x=>x.Name)).ToList();
            int i=prefs.Presets.FindIndex(x=>x.Name==p.Name && x.Key==p.Key && x.Parallelism==p.Parallelism);
            if (i<0 && !standard) { items.Add(Txt("自定义","Custom")); i=items.Count-2; }
            Fill("Presets",items.ToArray(),i+1);
        }
        void FillFormat() {
            var p=prefs.Current;
            Fill("Codec",new[]{"H.264 · MP4","H.265 · MP4"},p.Hevc?1:0);
            Fill("Quality",new[]{Txt("高画质","High"),Txt("均衡","Balanced"),Txt("小体积","Compact")},p.Quality);
            Fill("Size",new[]{Txt("原尺寸","Original"),"≤ 1080p","≤ 720p"},p.Size);
            Fill("Audio",new[]{"AAC · 48k","AAC · 44.1k"},p.SampleRate==48000?0:1);
            Fill("Device",new[]{Txt("自动选择","Automatic"),"Intel QSV","NVIDIA NVENC","AMD AMF","CPU"},(int)p.Device);
            Fill("Workers",new[]{"1","2","3","4"},p.Parallelism-1);
            FillPresets();
        }
        void Translate() {
            updating=true;
            Window.Title=Txt(Brand.Chinese+"  "+Brand.Name,Brand.Name)+"  "+Brand.Version;
            Label("Heading").Text=Txt(Brand.Chinese,Brand.Name);
            Label("Subtitle").Text=Txt(Brand.Name,"Video batch exporter");
            Btn("Lang").Content=Txt("English","简体中文");
            Label("SourceLabel").Text=Txt("扫描目录","Input folder");
            Label("DestinationLabel").Text=Txt("输出目录","Output folder");
            Btn("SourcePick").Content=Btn("DestinationPick").Content=Txt("选择","Browse");
            Label("FormatTitle").Text=Txt("导出设置","Export settings");
            Label("CodecLabel").Text=Txt("视频编码","Video");
            Label("QualityLabel").Text=Txt("画质","Quality");
            Label("SizeLabel").Text=Txt("分辨率","Resolution");
            Label("SizeLabel").ToolTip=Txt("限制短边，不放大。","Caps the short edge. No upscaling.");
            Label("AudioLabel").Text=Txt("音频","Audio");
            Label("DeviceLabel").Text=Txt("编码设备","Encoder");
            Label("WorkersLabel").Text=Txt("并行数","Workers");
            Box("Workers").ToolTip=Txt("并行处理至少 3 条时，额外分配一路给 CPU。","With 3+ active workers, one runs on CPU.");
            Label("QueueTitle").Text=Txt("任务队列","Queue");
            Btn("Save").Content=Txt("保存预设","Save preset");
            Btn("Scan").Content=Txt("重新扫描","Rescan");
            Btn("Groups").Content=Txt("文件夹统计","By folder");
            Btn("Open").Content=Txt("打开输出","Open output");
            var headings=L.English?new[]{"File","Folder","Size","Status"}:new[]{"视频文件","所在文件夹","大小","处理状态"};
            for (int i=0;i<headings.Length;i++) table.Columns[i].Header=headings[i];
            Fill("Scope",new[]{Txt("全部日期","All dates"),Txt("今天","Today"),Txt("昨天","Yesterday")},prefs.Scope);
            FillFormat();
            UpdatePaths();
            Buttons();
            Label("Empty").Text=Ready()?Txt("此范围内没有可处理的视频。","No videos for this date range."):
                Txt("选好两个目录后，这里会列出待处理的视频。","Choose both folders to list videos.");
            Hint(Txt("只导出新文件，始终保留原片。","Exports new files only. Originals stay untouched."));
            updating=false;
        }
        void UpdatePaths() {
            var main=Label("SourceValue");
            var dest=Label("DestinationValue");
            main.Text=String.IsNullOrEmpty(prefs.Source)?Txt("选择视频文件夹","Choose a video folder"):prefs.Source;
            dest.Text=String.IsNullOrEmpty(prefs.Destination)?Txt("选择成片保存位置","Choose where to save exports"):prefs.Destination;
            main.ToolTip=main.Text; dest.ToolTip=dest.Text;
            Btn("Tools").Content=toolPath==""?Txt("配置 FFmpeg","Set up FFmpeg"):Txt("●  FFmpeg 已连接","●  FFmpeg found");
            Btn("Tools").Foreground=toolPath==""?Brushes.Chocolate:Brushes.Teal;
            Btn("Tools").ToolTip=toolPath==""?Txt("从可信目录选择 ffmpeg.exe","Locate a trusted ffmpeg.exe"):toolPath;
        }
        bool Ready() { return !String.IsNullOrWhiteSpace(prefs.Source) && !String.IsNullOrWhiteSpace(prefs.Destination); }
        void Buttons() {
            bool busy=working || scanning;
            Find<Grid>("Paths").IsEnabled=Find<Border>("Options").IsEnabled=Box("Scope").IsEnabled=
                Btn("Tools").IsEnabled=Btn("Lang").IsEnabled=!busy;
            Btn("Scan").IsEnabled=!busy && Ready();
            Btn("Open").IsEnabled=Directory.Exists(prefs.Destination);
            Btn("Groups").IsEnabled=queue!=null && queue.Items.Count>0;
            Btn("Go").IsEnabled=busy || toolPath=="" || (Ready() && queue!=null && queue.Pending>0);
            Btn("Go").Content=busy?Txt("停止","Stop"):toolPath==""?Txt("配置 FFmpeg","Set up FFmpeg"):Txt("开始处理","Start batch");
        }
        void Hint(string text) { Label("Hint").Text=text; Label("Hint").ToolTip=text; }
        void Save() {
            if (settingsPath==null) return;
            try { prefs.Save(settingsPath); }
            catch (Exception e) { Hint(Txt("未能保存配置。","Could not save settings. ")+e.Message); }
        }
        async Task Changed() {
            Save();
            lastFolder="";
            UpdatePaths();
            if (Ready()) await Process(false);
            else Buttons();
        }
    }
}

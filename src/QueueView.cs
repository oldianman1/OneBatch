using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ClipBatch {
    public partial class MainView {
        void SetQueue(QueueList list) {
            queue=list;
            table.ItemsSource=list==null?null:list.Items;
            Label("Empty").Visibility=list==null || list.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
            SetCount();
        }
        void SetCount() {
            Label("Counts").Text=queue==null?"":String.Format(Txt("共 {0}   ·   完成 {1}   ·   失败 {2}   ·   跳过 {3}",
                "{0} total   ·   {1} done   ·   {2} failed   ·   {3} skipped"),queue.Items.Count,
                queue.Count(Stage.Done),queue.Count(Stage.Failed),queue.Count(Stage.Saved));
        }

        void UpdateProgress() {
            if (queue==null || !working || total==0) return;
            double completed=0;
            foreach (var job in queue.Items) {
                job.Refresh();
                if (job.State==Stage.Saved) continue;
                completed+=job.State==Stage.Done || job.State==Stage.Failed ? 1 : job.Percent/100.0;
            }
            SetCount();
            double fraction=Math.Min(1,completed/total);
            Find<ProgressBar>("Progress").Value=fraction*100;
            if (stop!=null && stop.IsCancellationRequested) return;
            if (selected.HasValue) {
                string encoder=prefs.Current.Encoder(selected.Value);
                if (selected.Value!=Device.CPU && Math.Min(total,prefs.Current.Parallelism)>=3) encoder+=" + CPU";
                if (selected.Value==Device.CPU && prefs.Current.Device!=Device.CPU && prefs.Current.Device!=Device.Auto)
                    encoder+=Txt("（硬件不可用）"," (hardware unavailable)");
                Hint(String.Format(Txt("正在处理  {0} / {1}    ·    {2}","Processing  {0} / {1}    ·    {2}"),
                    queue.Count(Stage.Done)+queue.Count(Stage.Failed),total,encoder));
            }
            double seconds=elapsed.Elapsed.TotalSeconds;
            Label("ETA").Text=seconds>=2 && fraction>.002 ?
                String.Format(Txt("预计剩余 {0}","About {0} left"),TimeSpan.FromSeconds(Math.Min(864000,seconds*(1-fraction)/fraction)).ToString(@"d\.hh\:mm\:ss").TrimStart('0').TrimStart('.')):
                Txt("正在估算…","Estimating…");
        }
        async Task Process(bool encode) {
            if (working || scanning || !Ready()) return;
            scanning=true;
            lastFolder="";
            selected=null;
            stop=new CancellationTokenSource();
            CancellationToken token=stop.Token;
            SetQueue(null);
            Label("ETA").Text="";
            Label("Empty").Text=Txt("正在扫描视频…","Looking for videos…");
            Hint(Txt("正在检查目录及导出记录…","Checking folders and export history…"));
            Find<ProgressBar>("Progress").Value=0;
            Buttons();
            try {
                var profile=prefs.Current.Copy();
                var scan=await Task.Run(()=>Catalog.Scan(prefs.Source,prefs.Destination,prefs.Scope,profile,token));
                token.ThrowIfCancellationRequested();
                SetQueue(scan);
                total=scan.Pending;
                Label("Empty").Text=Txt("此范围内没有视频，可更改日期再试。","No videos found. Try a different date range.");
                string message=String.Format(Txt("待处理 {0} 条   ·   原片保留，导出到新批次","{0} pending   ·   Original files stay untouched"),total);
                Hint(message+scan.WarningText);
                if (scan.Warnings.Count>0) Label("Hint").ToolTip=String.Join(Environment.NewLine,scan.Warnings.Take(10));
                if (!encode || total==0) return;
                working=true;
                scanning=false;
                Buttons();
                elapsed.Restart();
                Hint(Txt("正在试编码，检测设备…","Testing encoders…"));
                pulse.Start();
                var media=new Media(toolPath);
                var result=await Task.Run(()=>Batch.Run(scan,media,profile,token,device=>{
                    Window.Dispatcher.InvokeAsync(()=>{ selected=device; });
                }));
                UpdateProgress();
                lastFolder=result.Folder;
                var summary=String.Format(Txt("完成 {0} 条，失败 {1} 条   ·   统计已保存到批次目录",
                    "{0} done, {1} failed   ·   Reports saved in the batch folder"),result.Done,result.Failed);
                Hint((result.Cancelled?Txt("已停止   ·   ","Stopped   ·   "):"")+summary+scan.WarningText);
                Label("ETA").Text=Txt("耗时 ","Time ")+elapsed.Elapsed.ToString(@"hh\:mm\:ss");
            } catch (OperationCanceledException) {
                Label("Empty").Text=Txt("已停止，可重新扫描。","Stopped. Rescan to try again.");
                Label("ETA").Text="";
                Hint(Txt("已停止。","Stopped."));
            } catch (Exception e) {
                Label("Empty").Text=Txt("请检查目录和文件权限。","Check folders and permissions.");
                Label("ETA").Text="";
                Hint(e.GetBaseException().Message);
            } finally {
                pulse.Stop(); elapsed.Stop();
                stop.Dispose(); stop=null;
                scanning=false; working=false;
                if (queue!=null) foreach (var row in queue.Items) row.Refresh();
                SetCount();
                Buttons();
                if (closing) Window.Close();
            }
        }

        void SelectTools() {
            var picker=new Microsoft.Win32.OpenFileDialog { Title=Txt("选择可信来源的 ffmpeg.exe，旁边需有 ffprobe.exe",
                "Choose a trusted ffmpeg.exe next to ffprobe.exe"), Filter="FFmpeg|ffmpeg.exe",CheckFileExists=true };
            if (picker.ShowDialog(Window)!=true) return;
            string path=Path.GetDirectoryName(picker.FileName);
            if (!Media.Available(path)) {
                MessageBox.Show(Window,Txt("目录中需要同时有 ffmpeg.exe 和 ffprobe.exe。",
                    "The folder must contain both ffmpeg.exe and ffprobe.exe."),Brand.Name);
                return;
            }
            toolPath=prefs.Tools=path;
            Save(); UpdatePaths(); Buttons();
        }
        async void Pick(bool source) {
            using (var picker=new System.Windows.Forms.FolderBrowserDialog()) {
                picker.Description=source?Label("SourceLabel").Text:Label("DestinationLabel").Text;
                picker.SelectedPath=source?prefs.Source:prefs.Destination;
                picker.ShowNewFolderButton=!source;
                if (picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK) return;
                if (source) prefs.Source=picker.SelectedPath;
                else prefs.Destination=picker.SelectedPath;
            }
            await Changed();
        }
        void ShowOutput() {
            string path=Directory.Exists(lastFolder)?lastFolder:prefs.Destination;
            if (!Directory.Exists(path)) return;
            try { System.Diagnostics.Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.Windows),"explorer.exe"),"\""+Path.GetFullPath(path).TrimEnd('\\')+"\"")
                {UseShellExecute=false}); }
            catch (Exception ex) { Hint(ex.Message); }
        }
        Window Dialog(string title, double width, double height) {
            return new Window { Owner=Window,Title=title,Width=width,Height=height,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=Window.FontFamily,
                FontSize=14,ShowInTaskbar=false };
        }
        void SavePreset() {
            var dialog=Dialog(Txt("保存预设","Save preset"),395,193);
            dialog.ResizeMode=ResizeMode.NoResize;
            var stack=new StackPanel { Margin=new Thickness(20) };
            stack.Children.Add(new TextBlock {Text=Txt("预设名称，同名时更新","Preset name. Matching names are updated.")});
            var input=new TextBox {MaxLength=40,Text=prefs.Current.Name,Padding=new Thickness(6),Margin=new Thickness(0,10,0,12)};
            stack.Children.Add(input);
            var save=new Button {Content=Txt("保存","Save"),IsDefault=true,Width=88,Height=30,HorizontalAlignment=HorizontalAlignment.Right};
            save.Click+=delegate { if (!String.IsNullOrWhiteSpace(input.Text)) dialog.DialogResult=true; };
            stack.Children.Add(save); dialog.Content=stack;
            dialog.Loaded+=delegate { input.Focus(); input.SelectAll(); };
            if (dialog.ShowDialog()!=true) return;
            prefs.Current.Name=input.Text.Trim();
            prefs.SavePreset(prefs.Current);
            updating=true; FillPresets(); updating=false;
            Save();
        }
        void ShowGroups() {
            if (queue==null) return;
            var dialog=Dialog(Txt("文件夹统计","Folder totals"),785,455);
            var list=new DataGrid {IsReadOnly=true,AutoGenerateColumns=false,CanUserAddRows=false,HeadersVisibility=DataGridHeadersVisibility.Column,
                GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,RowHeight=36,Margin=new Thickness(16)};
            string[] headers=L.English?new[]{"Folder","Total","Done","Failed","Skipped","Remaining"}:
                new[]{"文件夹","总数","完成","失败","已跳过","未完成"};
            string[] names={"Group","Total","Done","Failed","Saved","Left"};
            for (int i=0;i<headers.Length;i++) list.Columns.Add(new DataGridTextColumn {
                Header=headers[i],Binding=new System.Windows.Data.Binding(names[i]),
                Width=i==0?new DataGridLength(1,DataGridLengthUnitType.Star):new DataGridLength(90)
            });
            list.ItemsSource=queue.Groups().ToList();
            dialog.Content=list;
            dialog.ShowDialog();
        }
#if TESTS
        public void Demo(QueueList data) {
            prefs.Source=@"D:\Media\Travel";
            prefs.Destination=@"D:\Exports";
            toolPath=@"D:\Tools\bin";
            prefs.Current=new Preset {Parallelism=3};
            Translate();
            SetQueue(data);
            working=true; total=data.Items.Count;
            Buttons();
            Hint(Txt("正在处理  3 / 8    ·    h264_qsv + CPU","Processing  3 / 8    ·    h264_qsv + CPU"));
            Label("ETA").Text=Txt("预计剩余 00:01:38","About 00:01:38 left");
            Find<ProgressBar>("Progress").Value=53;
        }
#endif
    }
}

using System;
using System.IO;
using System.Linq;
using System.Threading;
namespace ClipBatch {
    static class Tests {
        static void Check(bool ok, string name) {
            if (!ok) throw new Exception("FAIL " + name);
            Console.WriteLine("PASS " + name);
        }
        [STAThread] static int Main(string[] args) {
            try { Run(args); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
        static void Picture(MainView view,string path,bool english) {
            var queue=new QueueList();
            for (int i=0;i<8;i++) {
                queue.Items.Add(new Job {
                    PathName=String.Format(@"D:\Media\Travel\{0}\{1}.mp4",
                        i<3 ? "Day 01" : "Day 02",new[]{"Morning light","At the station","Night market","Ocean drive",
                            "The lighthouse","Blue hour","Mountain air","Home"}[i]),
                    Group=i<3 ? "Day 01" : "Day 02",Bytes=(38+i*6)*1048576L, Encoder="h264_qsv",
                    State=i<3?Stage.Done:i==3?Stage.Checking:i==4?Stage.Encoding:Stage.Ready,Percent=i==4?51:i<3?100:0
                });
            }
            view.Demo(queue);
            var root=(System.Windows.FrameworkElement)view.Window.Content;
            var size=new System.Windows.Size(1120,760);
            root.Measure(size);
            root.Arrange(new System.Windows.Rect(size));
            root.UpdateLayout();
            root.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(()=>{}));
            root.UpdateLayout();
            var grid=(System.Windows.Controls.DataGrid)view.Window.FindName("Queue");
            Check(grid.Columns.All(c=>c.ActualWidth>=100),"queue columns visible");
            var frame=new System.Windows.Media.Imaging.RenderTargetBitmap(1120,760,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            frame.Render(root);
            var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
            Directory.CreateDirectory(path);
            using (var file=new FileStream(Path.Combine(path,english?"en.png":"zh.png"),FileMode.CreateNew)) png.Save(file);
        }
        static void WaitForUi(MainView gui,System.Windows.Controls.Button scan) {
            var until=DateTime.UtcNow.AddSeconds(120);
            while (!scan.IsEnabled && DateTime.UtcNow<until) {
                gui.Window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(()=>{}));
                Thread.Sleep(20);
            }
            Check(scan.IsEnabled,"UI returned to idle");
        }
        static void Run(string[] args) {
            var today = new DateTime(2027,1,1);
            Check(Catalog.Day(@"camera\12月31日\12月31日-2",today,today)==today.AddDays(-1),"year boundary");
            Check(Catalog.Day(@"2026-04-06\part",today,today)==new DateTime(2026,4,6),"dated folder");
            Check(Catalog.Day(@"camera",today,today.AddDays(-2))==today.AddDays(-2),"file date fallback");
            Check(Catalog.Overlap(@"D:\Demo\in",@"D:\Demo\in\out"),"nested output blocked");
            Check(!Catalog.Overlap(@"D:\Demo\in",@"D:\Demo\inputs"),"distinct siblings");
            Check(Catalog.Day(@"１２月３１日",today,today)==today.AddDays(-1),"full width digits");
            Check(new Preset().Dimensions(new MediaInfo {Width=1919,Height=1079}).SequenceEqual(new[]{1918,1078}),
                "odd frame sizes never enlarged");
            var profile = new Preset { Parallelism=2 };
            Check(profile.Key != new Preset { Hevc=true }.Key,"codec affects resume key");
            Check(profile.Key == new Preset { Parallelism=1 }.Key,"worker count does not invalidate finished files");
            var config=new Preferences();
            profile.Name="Review";
            config.SavePreset(profile);
            profile.Hevc=true;
            Check(!config.Presets[0].Hevc,"preset snapshot");
            config.SavePreset(profile);
            Check(config.Presets.Count==1 && config.Presets[0].Hevc,"named preset updated");
            profile.Hevc=false;
            var app=new System.Windows.Application();
            // Off-screen tests need the same UI context normally installed by Application.Run.
            SynchronizationContext.SetSynchronizationContext(
                new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
            foreach (bool english in new[]{false,true}) {
                config.English=english;
                var view=new MainView(config,null);
                Check(view.Window.Title.Contains(Brand.Name) && view.Window.Title.Contains(Brand.Chinese)!=english,
                    english?"English UI":"Chinese UI");
                if (args.Length==1) Picture(view,args[0],english);
            }
            if (args.Length<=1) return;
            var tools = new Media(args[0]);
            var token = CancellationToken.None;
            var hw = tools.Choose(profile, token);
            Check(hw!=Device.Auto,"encoding probe selected " + hw);
            profile.Device=Device.CPU;
            Check(tools.Choose(profile,token)==Device.CPU,"explicit CPU selection");
            Check(tools.Probe(args[2],token).HasAudio,"audio fixture readable");
            Check(!tools.Probe(args[3],token).HasAudio,"silent fixture readable");
            var scratch=Path.Combine(args[1],Guid.NewGuid().ToString("N"));
            var configPath=Path.Combine(scratch,"profile","settings.json");
            config.Save(configPath);
            Check(Preferences.Load(configPath).Presets[0].Hevc,"round trip settings");
            var input=Path.Combine(scratch,"sources");
            var output=Path.Combine(scratch,"exports");
            Directory.CreateDirectory(Path.Combine(input,"folder A"));
            Directory.CreateDirectory(Path.Combine(input,"=folder B"));
            var a=Path.Combine(input,"folder A","demo & 样本.mp4");
            var b=Path.Combine(input,"=folder B","demo.mov");
            File.Copy(args[2],a);
            File.Copy(args[3],b);
            File.WriteAllText(Path.Combine(input,"invalid.mp4"),"broken");
            profile.Device=Device.Auto;
            var scan=Catalog.Scan(input,output,0,profile,token);
            Check(scan.Items.Count==3 && scan.Pending==3,"recursive scan");
            var result=Batch.Run(scan, tools,profile,token);
            Check(result.Done==2 && result.Failed==1,"two verified, one isolated failure");
            Check(File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(args[2])) &&
                  File.ReadAllBytes(b).SequenceEqual(File.ReadAllBytes(args[3])),"originals unchanged");
            Check(File.ReadAllLines(Path.Combine(result.Folder,"folders.csv")).Length==4,"three folder summaries");
            Check(!Directory.GetFiles(result.Folder,"*.partial.mp4").Any(),"no partial exports");
            var again=Catalog.Scan(input,output,0,profile,token);
            Check(again.Pending==1,"rescan skips verified files");
            Check(Catalog.Scan(input,output,0,new Preset {Hevc=true},token).Pending==3,"new preset requeues");
            string log=Path.Combine(result.Folder,"history.jsonl");
            using (var exclusive=new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.None)) {
                var retry=Catalog.Scan(input,output,0,profile,token);
                Check(retry.Pending==3 && retry.Warnings.Count==1,"locked history is reported and isolated");
            }
            File.AppendAllText(log,"{broken record\n");
            var partial=Catalog.Scan(input,output,0,profile,token);
            Check(partial.Pending==1 && partial.Warnings.Count==1,"bad history row preserves valid receipts");
            var captured=again.Items.First(x=>x.State==Stage.Saved);
            File.Move(captured.ExportPath,captured.ExportPath+".moved");
            Check(Catalog.Scan(input,output,0,profile,token).Pending==2,"missing result requeued");
            try {
                Catalog.Scan(input,Path.Combine(input,"sub"),0,profile,token);
                Check(false,"overlap");
            } catch (ArgumentException) { Check(true,"overlap rejected before writing"); }
            Check(!Directory.Exists(Path.Combine(input,"sub")),"input stays clean");
            var cpu = new Preset { Device=Device.CPU, Hevc=true, Size=2, SampleRate=44100 };
            var second=Batch.Run(Catalog.Scan(input,output,0,cpu,token),tools,cpu,token);
            Check(second.Done==2 && second.Failed==1,"HEVC real CPU batch");
            Check(Directory.GetFiles(second.Folder,"*.mp4").Select(x=>tools.Probe(x,token))
                .Any(x=>x.HasAudio && x.SampleRate==44100 && x.VideoCodec=="hevc"),"HEVC and AAC preset");
            var mix=new Preset {Parallelism=3, Quality=1};
            for (int i=0;i<4;i++) File.Copy(b,Path.Combine(input,"extra-"+i+".mov"));
            var parallel=Catalog.Scan(input,output,0,mix,token);
            var mixed=Batch.Run(parallel,tools,mix,token);
            Check(mixed.Done==6 && mixed.Failed==1 && parallel.Items.Any(x=>x.State==Stage.Done && x.Encoder=="libx264"),
                "three active workers with CPU lane");
            if (hw!=Device.CPU) Check(parallel.Items.Any(x=>x.State==Stage.Done && x.Encoder==mix.Encoder(hw)),
                "GPU and CPU both completed work");
            var cancelPreset=new Preset {Device=Device.CPU,Parallelism=1};
            var cancelQueue=Catalog.Scan(input,output,0,cancelPreset,token);
            using (var cts=new CancellationTokenSource()) {
                var task=System.Threading.Tasks.Task.Run(()=>Batch.Run(cancelQueue,tools,cancelPreset,cts.Token));
                var until=DateTime.UtcNow.AddSeconds(30);
                while (!task.IsCompleted && DateTime.UtcNow<until && !cancelQueue.Items.Any(x=>x.State==Stage.Encoding && x.Encoder!=""))
                    Thread.Sleep(5);
                cts.Cancel();
                var stopped=task.GetAwaiter().GetResult();
                Check(stopped.Cancelled && stopped.Done<6 && Directory.GetFiles(stopped.Folder,"*.partial.mp4").Length==0,
                    "stop active job safely");
                Check(Catalog.Scan(input,output,0,cancelPreset,token).Pending==7-stopped.Done,"stopped files stay pending");
            }
            Check(Directory.GetFiles(input,"*",SearchOption.AllDirectories).Length==7,"no source-side writes");
            var demo=new Preferences {Source=input,Destination=Path.Combine(scratch,"ui-out"),Tools=args[0]};
            var gui=new MainView(demo,null);
            var scanBtn=(System.Windows.Controls.Button)gui.Window.FindName("Scan");
            var go=(System.Windows.Controls.Button)gui.Window.FindName("Go");
            var grid=(System.Windows.Controls.DataGrid)gui.Window.FindName("Queue");
            scanBtn.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitForUi(gui,scanBtn);
            Check(grid.Items.Count==7 && go.IsEnabled,"UI scan and start availability");
            go.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            WaitForUi(gui,scanBtn);
            Check(grid.Items.Cast<Job>().Count(x=>x.State==Stage.Done)==6 && Directory.Exists(demo.Destination),
                "UI run completed and reported six videos");
            Console.WriteLine("QA "+scratch);
        }
    }
}

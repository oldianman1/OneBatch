using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ClipBatch {
    public class Summary {
        public string Folder;
        public int Done, Failed;
        public bool Cancelled;
    }

    public static class Batch {
        static string Csv(string text) {
            if (text==null) text="";
            if ("=+-@\t\r\n".Contains(text.TrimStart().FirstOrDefault())) text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }
        static StreamWriter NewFile(string path) {
            return new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read),
                                    new UTF8Encoding(true)) {AutoFlush=true};
        }

        static void Reports(QueueList scan, string folder) {
            using (var groups=NewFile(Path.Combine(folder,"folders.csv"))) {
                groups.WriteLine("Folder,Total,Done,Failed,Skipped,Unfinished");
                foreach (var row in scan.Groups())
                    groups.WriteLine("{0},{1},{2},{3},{4},{5}",Csv(row.Group),row.Total,row.Done,row.Failed,row.Saved,row.Left);
            }
            if (scan.Warnings.Count>0) {
                using (var warnings=NewFile(Path.Combine(folder,"scan-warnings.txt")))
                    foreach (var path in scan.Warnings) warnings.WriteLine(path);
            }
            using (var report=NewFile(Path.Combine(folder,"files.csv"))) {
                report.WriteLine("Input,Status,Encoder,Output,Details");
                foreach (var j in scan.Items)
                    report.WriteLine("{0},{1},{2},{3},{4}",Csv(j.PathName),j.State,Csv(j.Encoder),Csv(j.ExportPath),Csv(j.Error+j.Notice));
            }
        }

        static void Encode(Job job, Media media, Preset preset, Device device, string folder,
                           int index, CancellationToken token) {
            job.State=Stage.Encoding;
            if (!job.Unchanged()) throw new IOException(L.T("原片已变动，请重新扫描。","Source changed. Rescan first."));
            var info=media.Probe(job.PathName,token);
            info.Validate();
            string name=Path.GetFileNameWithoutExtension(job.FileName);
            if (name.Length>80) name=name.Substring(0,Char.IsHighSurrogate(name[79]) ? 79 : 80);
            string final=Path.Combine(folder,index.ToString("D4",CultureInfo.InvariantCulture)+"_"+name+".mp4");
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".partial.mp4");
            try {
                while (true) {
                    job.Encoder=preset.Encoder(device);
                    job.State=Stage.Encoding;
                    job.Percent=0;
                    try {
                        media.Export(job.PathName,temp,info,preset,device,p=>{
                            job.Percent=(int)(p*100);
                            if (p>=.9) job.State=Stage.Checking;
                        },token);
                        break;
                    } catch (InvalidDataException ex) {
                        if (device==Device.CPU) throw;
                        token.ThrowIfCancellationRequested();
                        job.Notice=L.T("硬件失败，已切换 CPU。","Retried on CPU. ")+ex.Message;
                        if (File.Exists(temp)) File.Delete(temp);
                        device=Device.CPU;
                    }
                }
                token.ThrowIfCancellationRequested();
                if (!job.Unchanged()) throw new IOException(L.T("转码期间原片有变动。","Source changed during export."));
                File.Move(temp,final);
                job.ExportPath=final;
            } finally {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public static Summary Run(QueueList scan, Media media, Preset preset, CancellationToken token,
                                  Action<Device> onDevice=null) {
            preset=preset.Copy();
            preset.Validate();
            if (preset.Key!=scan.Key || scan.Pending==0)
                throw new InvalidOperationException(L.T("请重新扫描待处理文件。","Rescan pending files."));
            Catalog.CheckRoots(scan.Input,scan.Output);
            var device=media.Choose(preset,token);
            if (onDevice!=null) onDevice(device);
            token.ThrowIfCancellationRequested();
            string folder=Path.Combine(scan.Output,Brand.Name+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture)
                +"-"+Guid.NewGuid().ToString("N").Substring(0,10));
            Directory.CreateDirectory(folder);
            var pending=scan.Items.Where(j=>j.State==Stage.Ready).ToArray();
            var json=new JavaScriptSerializer();
            using (var log=NewFile(Path.Combine(folder,"history.jsonl"))) {
                int workers=Math.Min(pending.Length,preset.Parallelism);
                int next=-1;
                var tasks=Enumerable.Range(0,workers).Select(slot=>Task.Run(delegate {
                    // With 3+ workers reserve one CPU lane for a hardware/CPU mix.
                    var lane=slot>=2 && slot==workers-1 ? Device.CPU : device;
                    while (!token.IsCancellationRequested) {
                        int index=Interlocked.Increment(ref next);
                        if (index>=pending.Length) break;
                        Job job=pending[index];
                        try {
                            Encode(job,media,preset,lane,folder,index+1,token);
                            lock (log) log.WriteLine(json.Serialize(new Receipt(job,scan.Key)));
                            job.Percent=100;
                            job.State=Stage.Done;
                        } catch (OperationCanceledException) { job.State=Stage.Stopped; }
                          catch (Exception ex) {
                            job.Error=ex.Message;
                            job.State=Stage.Failed;
                        }
                    }
                })).ToArray();
                Task.WaitAll(tasks);
            }
            Reports(scan,folder);
            return new Summary { Folder=folder,Done=scan.Count(Stage.Done),Failed=scan.Count(Stage.Failed),
                Cancelled=token.IsCancellationRequested };
        }
    }
}

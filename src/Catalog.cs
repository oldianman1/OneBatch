using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace ClipBatch {
    public enum Stage { Ready, Saved, Encoding, Checking, Done, Failed, Stopped }

    public class Job : System.ComponentModel.INotifyPropertyChanged {
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        Stage last=(Stage)(-1);
        int lastPercent=-1;
        string lastEncoder="";
        public string Ink {
            get {
                return State==Stage.Done ? "#108060" : State==Stage.Failed ? "#BF362A" :
                    State==Stage.Encoding || State==Stage.Checking ? "#C24B19" : "#707D92";
            }
        }
        // The UI timer calls this on the dispatcher, not on the encoder threads.
        public void Refresh() {
            var state=State;
            int pct=Percent;
            if (state==last && pct==lastPercent && lastEncoder==Encoder) return;
            last=state; lastPercent=pct; lastEncoder=Encoder;
            var changed=PropertyChanged;
            if (changed!=null) changed(this,new System.ComponentModel.PropertyChangedEventArgs(""));
        }
        public string PathName { get; set; }
        public string Group { get; set; }
        public string FileName { get { return Path.GetFileName(PathName); } }
        public long Bytes, Stamp;
        public string SizeText { get { return (Bytes/1048576.0).ToString("0.#")+" MB"; } }
        public string ExportPath="", Encoder="", Error="", Notice="";
        public volatile Stage State;
        public volatile int Percent;
        public bool Unchanged() {
            var f=new FileInfo(PathName);
            return f.Exists && f.Length==Bytes && f.LastWriteTimeUtc.Ticks==Stamp;
        }
        public string Detail { get { return Error!="" ? Error : Notice!="" ? Notice : ExportPath=="" ? PathName : ExportPath; } }
        public string Status {
            get {
                switch (State) {
                    case Stage.Saved: return L.T("已跳过","Skipped");
                    case Stage.Encoding: return Encoder+"   "+Percent+"%";
                    case Stage.Checking: return L.T("核验中","Verifying");
                    case Stage.Done: return L.T("已完成","Done")+" · "+Encoder;
                    case Stage.Failed: return L.T("失败","Failed");
                    case Stage.Stopped: return L.T("已停止","Stopped");
                    default: return L.T("待处理","Ready");
                }
            }
        }
    }

    public class FolderCount {
        public string Group { get; set; }
        public int Total { get; set; }
        public int Saved { get; set; }
        public int Done { get; set; }
        public int Failed { get; set; }
        public int Left { get; set; }
    }
    public class QueueList {
        public List<Job> Items = new List<Job>();
        public string Input, Output, Key;
        public HashSet<string> Warnings=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string WarningText {
            get { return Warnings.Count==0?"":String.Format(L.T("   ·   {0} 处读取异常","   ·   {0} scan warnings"),Warnings.Count); }
        }
        public IEnumerable<FolderCount> Groups() {
            foreach (var g in Items.GroupBy(x=>x.Group)) {
                var row=new FolderCount {Group=g.Key};
                foreach (var j in g) {
                    row.Total++;
                    switch (j.State) {
                        case Stage.Saved: row.Saved++; break;
                        case Stage.Done: row.Done++; break;
                        case Stage.Failed: row.Failed++; break;
                        default: row.Left++; break;
                    }
                }
                yield return row;
            }
        }
        public int Pending { get { return Items.Count(x=>x.State==Stage.Ready); } }
        public int Count(Stage s) { return Items.Count(x=>x.State==s); }
    }

    // Local ledger. Only trust a receipt for a file in its own batch folder.
    public class Receipt {
        public string Key, Source, Name;
        public long SourceSize, SourceStamp, Size, Stamp;
        public Receipt() {}
        public Receipt(Job job, string key) {
            var f=new FileInfo(job.ExportPath);
            Key=key; Source=job.PathName; SourceSize=job.Bytes; SourceStamp=job.Stamp;
            Name=f.Name; Size=f.Length; Stamp=f.LastWriteTimeUtc.Ticks;
        }
        public void Restore(string folder, string key, Dictionary<string,Job> pending) {
            Job job;
            if (Key!=key || Source==null || !pending.TryGetValue(Source,out job) || SourceSize!=job.Bytes ||
                SourceStamp!=job.Stamp || String.IsNullOrEmpty(Name) || Path.GetFileName(Name)!=Name ||
                !Name.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase)) return;
            var f=new FileInfo(Path.Combine(folder,Name));
            if (f.Exists && (f.Attributes & FileAttributes.ReparsePoint)==0 && f.Length==Size &&
                f.LastWriteTimeUtc.Ticks==Stamp) {
                job.State=Stage.Saved;
                job.ExportPath=f.FullName;
            }
        }
    }

    public static class Catalog {
        static readonly Regex DateName = new Regex(
            @"^(?:([0-9]{4})[年./_-])?([0-9]{1,2})[月./_-]([0-9]{1,2})日?(?:$|[- _].*)",
            RegexOptions.CultureInvariant);
        public static DateTime Day(string folder, DateTime today, DateTime fileDate) {
            foreach (var name in folder.Split('\\','/').Reverse()) {
                var m = DateName.Match(name.Normalize(System.Text.NormalizationForm.FormKC));
                if (!m.Success) continue;
                int month = int.Parse(m.Groups[2].Value), day = int.Parse(m.Groups[3].Value);
                bool yearGiven = m.Groups[1].Success;
                int year = yearGiven ? int.Parse(m.Groups[1].Value) : today.Year;
                if (!yearGiven && month == 12 && today.Month == 1) year--;
                if (year>0 && month>=1 && month<=12 && day>=1 && day<=DateTime.DaysInMonth(year,month))
                    return new DateTime(year,month,day);
            }
            return fileDate.Date;
        }

        public static string Root(string path) {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path,@"^[a-zA-Z]:[\\/]"))
                throw new ArgumentException(L.T("请选择本地磁盘目录。","Select a local drive folder."));
            return Path.GetFullPath(path).TrimEnd('\\') + "\\";
        }
        public static bool Overlap(string a, string b) {
            string x=Root(a), y=Root(b);
            return x.StartsWith(y,StringComparison.OrdinalIgnoreCase) ||
                   y.StartsWith(x,StringComparison.OrdinalIgnoreCase);
        }
        static readonly HashSet<string> Supported=new HashSet<string>(
            new[]{".mp4",".mov",".m4v",".mkv",".avi",".webm"},StringComparer.OrdinalIgnoreCase);

        public static void CheckRoots(string input, string output) {
            if (Overlap(input,output)) throw new ArgumentException(L.T("输入和输出应分开，不能相同或互相包含。",
                "Input and output must be separate, non-nested folders."));
            foreach (var path in new[]{Root(input),Root(output)}) {
                var drive=new DriveInfo(path.Substring(0,1));
                if (drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)
                    throw new ArgumentException(L.T("请选择本地磁盘或移动硬盘。","Choose a local or removable drive."));
                for (var d=new DirectoryInfo(path); d!=null; d=d.Parent) {
                    if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint)!=0)
                        throw new ArgumentException(L.T("请选择真实目录，不能使用链接。","Select actual folders, not links."));
                }
            }
            if (!Directory.Exists(input)) throw new DirectoryNotFoundException(input);
        }

        public static QueueList Scan(string input, string output, int scope, Preset preset, CancellationToken token) {
            preset.Validate();
            input=Root(input); output=Root(output);
            CheckRoots(input,output);
            var scan=new QueueList { Input=input,Output=output,Key=preset.Key };
            var todo=new Stack<DirectoryInfo>();
            todo.Push(new DirectoryInfo(input));
            var today=DateTime.Today;
            while (todo.Count>0) {
                token.ThrowIfCancellationRequested();
                var dir=todo.Pop();
                try {
                    foreach (var entry in dir.EnumerateFileSystemInfos()) {
                        token.ThrowIfCancellationRequested();
                        if ((entry.Attributes & (FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden))!=0)
                            continue;
                        if (entry is DirectoryInfo) { todo.Push((DirectoryInfo)entry); continue; }
                        var f=(FileInfo)entry;
                        if (!Supported.Contains(f.Extension) || f.Name.EndsWith(".partial.mp4",StringComparison.OrdinalIgnoreCase)) continue;
                        if (scope!=0 && Day(dir.FullName,today,f.LastWriteTime)!=today.AddDays(1-scope)) continue;
                        var group=dir.FullName.TrimEnd('\\');
                        scan.Items.Add(new Job { PathName=f.FullName,Bytes=f.Length,Stamp=f.LastWriteTimeUtc.Ticks,
                            Group=group.Length<input.Length ? "." : group.Substring(input.Length) });
                    }
                } catch (IOException) { if (dir.Parent==null || Root(dir.FullName)==input) throw; scan.Warnings.Add(dir.FullName); }
                  catch (UnauthorizedAccessException) { if (Root(dir.FullName)==input) throw; scan.Warnings.Add(dir.FullName); }
            }
            scan.Items.Sort((x,y)=>StringComparer.OrdinalIgnoreCase.Compare(x.PathName,y.PathName));
            if (!Directory.Exists(output)) return scan;
            var pending=scan.Items.ToDictionary(x=>x.PathName,StringComparer.OrdinalIgnoreCase);
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            foreach (var dir in new DirectoryInfo(output).EnumerateDirectories(Brand.Name+"-*")) {
                token.ThrowIfCancellationRequested();
                string log=Path.Combine(dir.FullName,"history.jsonl");
                try {
                    if ((dir.Attributes & FileAttributes.ReparsePoint)!=0) continue;
                    if ((File.GetAttributes(log)&FileAttributes.ReparsePoint)!=0) continue;
                    foreach (string line in File.ReadLines(log)) {
                        token.ThrowIfCancellationRequested();
                        try {
                            var row=json.Deserialize<Receipt>(line);
                            if (row==null || row.Key==null) scan.Warnings.Add(log);
                            else row.Restore(dir.FullName,scan.Key,pending);
                        } catch (ArgumentException) { scan.Warnings.Add(log); }
                          catch (InvalidOperationException) { scan.Warnings.Add(log); }
                          catch (FormatException) { scan.Warnings.Add(log); }
                          catch (OverflowException) { scan.Warnings.Add(log); }
                    }
                } catch (FileNotFoundException) { }
                  catch (IOException) { scan.Warnings.Add(log); }
                  catch (UnauthorizedAccessException) { scan.Warnings.Add(log); }
            }
            return scan;
        }
    }
}

using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ClipBatch
{
    public class MediaInfo {
        public int Width, Height, SampleRate, Channels, VideoStreams, AudioStreams, OtherStreams, Index;
        public long Frames;
        public double Seconds, Fps;
        public bool HasAudio, Hdr;
        public string PixelFormat, VideoCodec, AudioCodec;
        public void Validate() {
            if (VideoStreams!=1 || AudioStreams>1 || OtherStreams>0 || (HasAudio && (Channels<1 || Channels>2)))
                throw new NotSupportedException(L.T("仅支持单视频轨及可选的单路单声道或立体声，不能丢弃其他轨道。",
                    "Expected one video and optionally one mono/stereo track. Extra tracks will not be dropped."));
            if (Hdr || (PixelFormat!="yuv420p" && PixelFormat!="nv12"))
                throw new NotSupportedException(L.T("仅支持 8 位 4:2:0 SDR 视频。","Only 8-bit 4:2:0 SDR is supported."));
        }
    }

    public class Media {
        readonly string ffmpeg, ffprobe;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public Media(string tools) {
            ffmpeg = Path.Combine(Path.GetFullPath(tools),"ffmpeg.exe");
            ffprobe = Path.Combine(Path.GetFullPath(tools),"ffprobe.exe");
        }

        public static bool Available(string dir) {
            return !String.IsNullOrWhiteSpace(dir) && Path.IsPathRooted(dir) &&
                File.Exists(Path.Combine(dir,"ffmpeg.exe")) && File.Exists(Path.Combine(dir,"ffprobe.exe"));
        }

        // Use a real encode, because a compiled-in encoder may have no matching driver.
        public Device Choose(Preset settings, CancellationToken token) {
            settings.Validate();
            Device[] order=settings.Device==Device.Auto
                ? new[]{Device.Intel,Device.Nvidia,Device.Amd,Device.CPU}
                : settings.Device==Device.CPU ? new[]{Device.CPU} : new[]{settings.Device,Device.CPU};
            foreach (Device device in order) {
                var args=new List<string>{"-v","error","-nostdin","-f","lavfi","-i",
                    "color=black:s=640x360:r=25","-frames:v","3","-an"};
                settings.AddEncoder(args,device);
                args.AddRange(new[]{"-f","null","-"});
                try {
                    Run(ffmpeg,args,token,null,L.T("编码器不可用","Encoder unavailable"),null);
                    return device;
                } catch (InvalidDataException) { if(device==Device.CPU) throw; }
                  catch (TimeoutException) { if(device==Device.CPU) throw; }
            }
            throw new NotSupportedException("FFmpeg");
        }

        // Windows CommandLineToArgvW escaping. No shell, no user-defined command strings.
        static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            int n = 0;
            foreach (char c in s)
            {
                if (c == '\\') { n++; continue; }
                b.Append('\\', c == '"' ? n * 2 + 1 : n);
                b.Append(c); n = 0;
            }
            return b.Append('\\', n * 2).Append('"').ToString();
        }

        static byte[] Run(string exe, List<string> args, CancellationToken token, string temp,
                          string failure, Action<string> onLine)
        {
            token.ThrowIfCancellationRequested();
            if (!File.Exists(exe)) throw new FileNotFoundException(L.T("缺少组件 ","Missing tool ") + Path.GetFileName(exe));
            var start = new ProcessStartInfo(exe, String.Join(" ", args.ConvertAll(Quote)))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8
            };
            if (temp != null)
            {
                start.WorkingDirectory = temp;
                foreach (var key in new string[] { "TEMP", "TMP", "TMPDIR" }) start.EnvironmentVariables[key] = temp;
            }
            start.EnvironmentVariables.Remove("FFREPORT");
            using (var p = new Process { StartInfo = start })
            using (var bytes = new MemoryStream())
            {
                p.Start();
                Action kill = delegate {
                    try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {}
                };
                using (token.Register(kill))
                {
                    try
                    {
                        Task<string> errors = p.StandardError.ReadToEndAsync();
                        Task read;
                        if (onLine == null) read = p.StandardOutput.BaseStream.CopyToAsync(bytes);
                        else read = Task.Run(delegate {
                            string line;
                            while ((line = p.StandardOutput.ReadLine()) != null) onLine(line);
                        });
                        Stopwatch sw = Stopwatch.StartNew();
                        while (!p.WaitForExit(150))
                        {
                            if (read.IsFaulted) read.GetAwaiter().GetResult();
                            if (onLine == null && sw.Elapsed.TotalSeconds > (args.Contains("lavfi") ? 10 : 50))
                                throw new TimeoutException(L.T("读取超时，请检查磁盘。","Read timed out. Check the drive."));
                        }
                        read.GetAwaiter().GetResult();
                        string err = errors.GetAwaiter().GetResult().Trim();
                        token.ThrowIfCancellationRequested();
                        if (p.ExitCode != 0)
                        {
                            if (err.Length > 300) err = err.Substring(0,300) + "…";
                            throw new InvalidDataException(failure + (err.Length > 0 ? " · " + err : ""));
                        }
                        return bytes.ToArray();
                    }
                    finally
                    {
                        if (!p.HasExited) { kill(); p.WaitForExit(5000); }
                    }
                }
            }
        }

        static Dictionary<string,object> Dict(object o)
        {
            return o as Dictionary<string,object> ?? new Dictionary<string,object>();
        }
        static object Get(Dictionary<string,object> d, string key)
        {
            object value;
            return d.TryGetValue(key,out value) ? value : null;
        }
        static string Text(Dictionary<string,object> d, string key)
        {
            return Convert.ToString(Get(d,key), Inv) ?? "";
        }
        static double Num(string text)
        {
            double x;
            return Double.TryParse(text, NumberStyles.Float, Inv, out x) && !Double.IsNaN(x) && !Double.IsInfinity(x) ? x : 0;
        }
        static double Rate(string text)
        {
            string[] parts = text.Split('/');
            if (parts.Length == 1) return Num(text);
            double den = Num(parts[1]);
            return den > 0 ? Num(parts[0]) / den : 0;
        }

        public MediaInfo Probe(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            path = Path.GetFullPath(path);
            if (!File.Exists(path)) throw new FileNotFoundException(L.T("文件不存在或磁盘未连接。","File or drive unavailable."),path);
            var args = new List<string> { "-v","error","-protocol_whitelist","file","-show_streams","-show_format","-of","json","-i",path };
            byte[] data = Run(ffprobe,args,token,null,L.T("读取视频信息失败","Probe failed"),null);
            var root = Dict(new JavaScriptSerializer { MaxJsonLength = 16777216 }.DeserializeObject(Encoding.UTF8.GetString(data)));
            var info = new MediaInfo();
            var format = Dict(Get(root,"format"));
            info.Seconds = Num(Text(format,"duration"));
            foreach (var item in (Get(root,"streams") as object[] ?? new object[0]))
            {
                var s = Dict(item);
                string type = Text(s,"codec_type");
                if(type=="video")info.VideoStreams++;
                else if(type=="audio")info.AudioStreams++;
                else info.OtherStreams++;
                if (type == "audio" && !info.HasAudio)
                {
                    info.HasAudio = true;
                    info.AudioCodec = Text(s,"codec_name");
                    info.SampleRate=(int)Num(Text(s,"sample_rate"));
                    info.Channels = (int)Num(Text(s,"channels"));
                }
                if (type != "video" || info.Width != 0 || Text(Dict(Get(s,"disposition")),"attached_pic")=="1") continue;
                info.Frames=(long)Num(Text(s,"nb_frames"));
                info.Index = (int)Num(Text(s,"index"));
                info.Width = (int)Num(Text(s,"width"));
                info.Height = (int)Num(Text(s,"height"));
                info.VideoCodec = Text(s,"codec_name");
                info.PixelFormat=Text(s,"pix_fmt");
                info.Fps = Rate(Text(s,"avg_frame_rate"));
                if (info.Fps <= 0) info.Fps = Rate(Text(s,"r_frame_rate"));
                if (info.Seconds <= 0) info.Seconds = Num(Text(s,"duration"));
                int rotation = (int)Num(Text(Dict(Get(s,"tags")),"rotate"));
                string transfer = Text(s,"color_transfer");
                info.Hdr = transfer=="smpte2084" || transfer=="arib-std-b67";
                foreach (var side in (Get(s,"side_data_list") as object[] ?? new object[0]))
                {
                    var kv = Dict(side);
                    if (kv.ContainsKey("rotation")) rotation = (int)Num(Text(kv,"rotation"));
                    if (Text(kv,"side_data_type").IndexOf("DOVI",StringComparison.OrdinalIgnoreCase)>=0) info.Hdr=true;
                }
                if (rotation%180==90 || rotation%180==-90)
                {
                    int w=info.Width; info.Width=info.Height; info.Height=w;
                }
            }
            if (info.Width < 2 || info.Height < 2 || info.Seconds <= 0)
                throw new InvalidDataException(L.T("视频轨道或时长无效。","No valid video or duration."));
            return info;
        }

        static List<string> Input() {
            return new List<string>{"-nostdin","-hide_banner","-loglevel","error","-protocol_whitelist","file",
                "-threads","4","-filter_threads","2","-xerror"};
        }

        public void Export(string source, string destination, MediaInfo info, Preset settings,
                           Device device, Action<double> progress, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            info.Validate();
            var temp = Path.GetDirectoryName(destination);
            var size=settings.Dimensions(info);
            var args=Input();
            args.AddRange(new[]{"-n","-i",source,"-map","0:"+info.Index,"-map_metadata","0",
                "-vf","scale="+size[0]+":"+size[1]+":flags=lanczos","-fps_mode:v","passthrough"});
            settings.AddEncoder(args,device);
            if (settings.Hevc) args.AddRange(new[]{"-tag:v","hvc1"});
            if (info.HasAudio) args.AddRange(new[]{"-map","0:a:0","-c:a","aac","-b:a","160k",
                "-ar",settings.SampleRate.ToString(Inv)});
            args.AddRange(new[]{"-metadata","software="+Brand.Name+" / FFmpeg / "+settings.Encoder(device),
                "-movflags","+faststart+use_metadata_tags","-progress","pipe:1","-nostats","-f","mp4",destination});
            Run(ffmpeg,args,token,temp,L.T("转码失败","Encode failed"),delegate(string line) {
                const string prefix="out_time_us=";
                if (line.StartsWith(prefix,StringComparison.Ordinal))
                    progress(Math.Min(.89, Math.Max(0,Num(line.Substring(prefix.Length))/1000000.0/info.Seconds*.89)));
            });
            progress(.90);
            var output=Probe(destination,token);
            output.Validate();
            if (output.VideoCodec!=(settings.Hevc?"hevc":"h264") || output.HasAudio!=info.HasAudio ||
                (output.HasAudio && (output.AudioCodec!="aac" || output.SampleRate!=settings.SampleRate ||
                    output.Channels!=info.Channels)) || output.Width!=size[0] || output.Height!=size[1] ||
                (info.Frames>0 && output.Frames>0 && info.Frames!=output.Frames) ||
                Math.Abs(output.Seconds-info.Seconds)>Math.Max(0.25,info.Fps>0 ? 2/info.Fps : .5))
                throw new InvalidDataException(L.T("成片的轨道、尺寸、帧数或时长不符。","Track, size, frame count or duration mismatch."));
            var check=Input();
            check.AddRange(new[]{"-i",destination,"-map","0:V:0","-map","0:a:0?","-f","null","-"});
            Run(ffmpeg,check,token,temp,L.T("全片解码失败","Full decode failed"),delegate(string ignored){});
            progress(.99);
        }
    }
}

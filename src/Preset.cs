using System;
using System.Collections.Generic;
using System.Globalization;

namespace ClipBatch {
    public enum Device { Auto, Intel, Nvidia, Amd, CPU }

    public class Preset {
        public string Name = "";
        public int Quality, Size, Parallelism=2;
        public int SampleRate=48000;
        public bool Hevc;
        public Device Device;
        public Preset Copy() { return (Preset)MemberwiseClone(); }

        // Parallelism, name and the actual fallback device do not affect the requested format.
        public string Key {
            get {
                return String.Format(CultureInfo.InvariantCulture,"v1-{0}-{1}-{2}-{3}-{4}",
                    Hevc ? "hevc" : "avc",Quality,Size,SampleRate,Device);
            }
        }
        public void Validate() {
            if (Parallelism<1 || Parallelism>4 || Quality<0 || Quality>2 || Size<0 || Size>2 ||
                (SampleRate!=44100 && SampleRate!=48000) || !Enum.IsDefined(typeof(Device),Device))
                throw new ArgumentException(L.T("预设参数不正确。","Invalid preset."));
        }

        public string Encoder(Device actual) {
            var prefix=Hevc ? "hevc_" : "h264_";
            switch(actual) {
                case Device.Intel: return prefix+"qsv";
                case Device.Nvidia: return prefix+"nvenc";
                case Device.Amd: return prefix+"amf";
                case Device.CPU: return Hevc ? "libx265" : "libx264";
                default: throw new ArgumentException("Device");
            }
        }

        public void AddEncoder(List<string> args, Device actual) {
            Validate();
            string q=(Hevc ? new[]{"20","24","29"} : new[]{"18","22","27"})[Quality];
            args.AddRange(new[]{"-c:v",Encoder(actual),"-pix_fmt",actual==Device.CPU?"yuv420p":"nv12"});
            switch(actual) {
                case Device.Intel:
                    args.AddRange(new[]{"-preset","medium","-global_quality",q,"-async_depth","6"});
                    if (!Hevc) args.AddRange(new[]{"-look_ahead","0"});
                    break;
                case Device.Nvidia:
                    args.AddRange(new[]{"-preset","p4","-rc","vbr","-cq",q,"-b:v","0"});
                    break;
                case Device.Amd:
                    args.AddRange(new[]{"-quality","balanced","-rc","cqp","-qp_i",q,"-qp_p",q});
                    break;
                case Device.CPU:
                    args.AddRange(new[]{"-threads:v","4","-preset","fast","-crf",q});
                    if (Hevc) args.AddRange(new[]{"-x265-params","pools=4:frame-threads=2:log-level=error"});
                    break;
            }
        }
        public int[] Dimensions(MediaInfo info) {
            int w=info.Width, h=info.Height;
            int cap=Size==1 ? 1080 : Size==2 ? 720 : Math.Min(w,h);
            int edge=Math.Min(w,h);
            cap=Math.Min(edge,cap);
            return new[]{Math.Max(2,(int)((long)w*cap/edge/2*2)),Math.Max(2,(int)((long)h*cap/edge/2*2))};
        }
    }
}

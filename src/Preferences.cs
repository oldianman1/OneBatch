using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace ClipBatch {
    public class Preferences {
        public string Source="", Destination="", Tools="";
        public bool English=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="zh";
        public int Scope;
        public Preset Current=new Preset();
        public List<Preset> Presets=new List<Preset>();

        public void SavePreset(Preset preset) {
            preset.Validate();
            if (String.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length>40)
                throw new ArgumentException(L.T("预设名称限 1 到 40 个字符。","Use a name with 1 to 40 characters."));
            int i=Presets.FindIndex(p=>String.Equals(p.Name,preset.Name,StringComparison.OrdinalIgnoreCase));
            if (i<0) Presets.Add(preset.Copy());
            else Presets[i]=preset.Copy();
        }

        public static Preferences Load(string path) {
            if (!File.Exists(path)) return new Preferences();
            try {
                var p=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(path));
                if (p==null || p.Current==null || p.Presets==null || p.Scope<0 || p.Scope>2) return new Preferences();
                p.Current.Validate();
                foreach (var item in p.Presets) {
                    if (item==null || String.IsNullOrWhiteSpace(item.Name)) return new Preferences();
                    item.Validate();
                }
                return p;
            } catch (Exception) { return new Preferences(); }
        }

        public void Save(string path) {
            var dir=Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp=Path.Combine(dir.FullName,Guid.NewGuid().ToString("N")+".tmp");
            try {
                File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(this),new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            } finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        public static string FindTools(string configured) {
            if (Media.Available(configured)) return configured;
            string app=AppDomain.CurrentDomain.BaseDirectory;
            foreach (string folder in new[]{Path.Combine(app,"tools","bin"),Path.Combine(app,"tools"),app})
                if (Media.Available(folder)) return folder;
            foreach (string item in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')) {
                string folder=item.Trim().Trim('"');
                if (Media.Available(folder)) return folder;
            }
            return "";
        }
    }
}

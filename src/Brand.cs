using System.Reflection;
[assembly: AssemblyTitle(ClipBatch.Brand.Name)]
[assembly: AssemblyProduct(ClipBatch.Brand.Name)]
[assembly: AssemblyVersion("1.0.0.0")]
namespace ClipBatch {
    public static class Brand {
        public const string Name = "OneBatch", Chinese = "一锅出", Version = "1.0.0";
    }
    public static class L {
        public static bool English;
        public static string T(string zh, string en) { return English ? en : zh; }
    }
}

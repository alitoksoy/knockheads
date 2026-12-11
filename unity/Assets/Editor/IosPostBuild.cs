#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace Knockheads.EditorTools
{
    /// <summary>
    /// iOS 14+: yerel ağdaki sunucuya (Mac'teki prototip sunucusu) bağlanmak için "Yerel Ağ" izni gerekir;
    /// izin penceresi bu açıklamayla gösterilir.
    /// </summary>
    public static class IosPostBuild
    {
        [PostProcessBuild]
        public static void OnPostprocessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            var plistPath = Path.Combine(path, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("NSLocalNetworkUsageDescription",
                "Knockheads prototipi yerel ağdaki oyun sunucusuna bağlanır.");
            plist.WriteToFile(plistPath);
        }
    }
}
#endif

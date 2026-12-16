using System.IO;
using Knockheads.Game;
using UnityEngine;

namespace Knockheads.EditorTools
{
    /// <summary>Kodla üretilen sesleri (SoundFx) dinlemek için WAV olarak yazar: -executeMethod ...SoundExport.Export [-out klasör]</summary>
    public static class SoundExport
    {
        public static void Export()
        {
            var args = System.Environment.GetCommandLineArgs();
            var dir = "Builds/Sounds";
            for (var i = 0; i < args.Length - 1; i++) if (args[i] == "-out") dir = args[i + 1];
            Directory.CreateDirectory(dir);
            for (var k = 0; k < (int)SoundFx.Kind.Count; k++)
            {
                var kind = (SoundFx.Kind)k;
                Write(Path.Combine(dir, $"{k:00}_{kind}.wav"), SoundFx.Samples(kind), SoundFx.SampleRate);
            }
            Debug.Log($"[SoundExport] {(int)SoundFx.Kind.Count} ses yazıldı: {Path.GetFullPath(dir)}");
        }

        static void Write(string path, float[] data, int rate)
        {
            using var w = new BinaryWriter(File.Create(path));
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + data.Length * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(data.Length * 2);
            foreach (var x in data) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(x, -1f, 1f) * 32767f));
        }
    }
}

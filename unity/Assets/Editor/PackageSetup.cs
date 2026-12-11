using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Knockheads.EditorTools
{
    /// <summary>
    /// Batchmode'da gerekli paketleri Unity sürümüne uygun sürümle ekler:
    /// Unity -batchmode -nographics -projectPath unity -executeMethod Knockheads.EditorTools.PackageSetup.Run
    /// </summary>
    public static class PackageSetup
    {
        static readonly string[] Packages =
        {
            "com.unity.netcode.gameobjects",
            "com.unity.transport",
        };

        static AddAndRemoveRequest _request;

        public static void Run()
        {
            _request = Client.AddAndRemove(Packages, null);
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (!_request.IsCompleted) return;
            EditorApplication.update -= Poll;

            if (_request.Status == StatusCode.Success)
            {
                foreach (var p in _request.Result.Where(p => Packages.Contains(p.name)))
                    Debug.Log($"[PackageSetup] {p.name}@{p.version}");
                EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError($"[PackageSetup] {_request.Error?.message}");
                EditorApplication.Exit(1);
            }
        }
    }
}

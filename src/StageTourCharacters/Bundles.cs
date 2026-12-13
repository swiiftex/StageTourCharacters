using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;

namespace StageTourCharacters;

/// <summary>
/// Asset bundle loading. MelonLoader's wrapper for AssetBundle.LoadFromFile passes the path through a span method
/// this game's runtime does not have, so the path goes straight to the engine function as the engine expects it:
/// a pointer to the UTF-16 characters and their count. The engine returns the bundle as a GC handle.
/// </summary>
internal static unsafe class Bundles
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Span
    {
        public char* Begin;
        public int Length;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr LoadFromFileFn(Span* path, uint crc, ulong offset);

    private static LoadFromFileFn? _loadFromFile;
    private static List<string>? _messages;
    private static Application.LogCallback? _listener;

    /// <summary>Unity's warnings and errors while the bundle loaded, for reporting why it failed.</summary>
    public static IReadOnlyList<string> Messages => _messages ?? new List<string>();

    public static AssetBundle? LoadFromFile(string path)
    {
        _loadFromFile ??= IL2CPP.ResolveICall<LoadFromFileFn>("UnityEngine.AssetBundle::LoadFromFile_Internal_Injected");
        _messages = new List<string>();
        _listener ??= DelegateSupport.ConvertDelegate<Application.LogCallback>(new Action<string, string, LogType>((text, _, type) =>
        {
            if (type != LogType.Log) _messages?.Add($"{type}: {text}");
        }));
        Application.add_logMessageReceived(_listener);
        try
        {
            fixed (char* p = path)
            {
                var span = new Span { Begin = p, Length = path.Length };
                var handle = _loadFromFile(&span, 0, 0);
                if (handle == IntPtr.Zero) return null;
                var native = IL2CPP.il2cpp_gchandle_get_target(handle);
                return native == IntPtr.Zero ? null : new AssetBundle(native);
            }
        }
        finally
        {
            Application.remove_logMessageReceived(_listener);
        }
    }

    public static Object? LoadAsset(AssetBundle bundle, string name) => bundle.LoadAsset(name, Il2CppType.Of<GameObject>());
}

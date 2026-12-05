using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hopdrop.Core;

/// <summary>The four C functions of hopdrop_ffi.dll (windows/ffi).</summary>
internal static partial class Native
{
    private const string Dll = "hopdrop_ffi";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void EventCallback(IntPtr json);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr hd_start(byte[] config, EventCallback onEvent);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr hd_call(ulong handle, byte[] method, byte[]? args);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    public static extern void hd_release(ulong handle);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void hd_free(IntPtr s);

    public static JsonNode? Start(string configJson, EventCallback onEvent) =>
        Take(hd_start(Utf8(configJson), onEvent));

    public static JsonNode? Call(ulong handle, string method, JsonNode? args = null) =>
        Take(hd_call(handle, Utf8(method), args is null ? null : Utf8(args.ToJsonString())));

    public static string Read(IntPtr s) => Marshal.PtrToStringUTF8(s) ?? "";

    /// <summary>Reads a reply, frees it, and returns its "ok" value or throws its "err".</summary>
    private static JsonNode? Take(IntPtr p)
    {
        string text;
        try { text = Read(p); }
        finally { hd_free(p); }
        var reply = JsonNode.Parse(text) as JsonObject ?? throw new CoreException("io", "bad reply from the core");
        if (reply.TryGetPropertyValue("err", out var err) && err is JsonObject e)
            throw new CoreException((string?)e["kind"] ?? "io", (string?)e["message"] ?? "");
        return reply["ok"];
    }

    private static byte[] Utf8(string s)
    {
        var n = System.Text.Encoding.UTF8.GetByteCount(s);
        var b = new byte[n + 1];
        System.Text.Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
        return b;
    }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };
}

/// <summary>An error from the core, such as a refused code or a network failure.</summary>
public sealed class CoreException(string kind, string message) : Exception(message)
{
    /// <summary>io, network, unknownPeer, unknownTransfer, invalidInput, refused or unavailable.</summary>
    public string Kind { get; } = kind;

    /// <summary>The message as a sentence, for a toast.</summary>
    public string Sentence => Message.Length == 0 ? "Something went wrong" : char.ToUpperInvariant(Message[0]) + Message[1..];
}

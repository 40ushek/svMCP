using ModelContextProtocol.Server;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TeklaMcpServer.Tools;

[McpServerToolType]
public static partial class ModelTools
{
    private static readonly string BridgePath = ResolveBridgePath();
    private static readonly PersistentBridge Bridge = new(
        BridgePath,
        Path.GetDirectoryName(BridgePath) ?? AppContext.BaseDirectory,
        ["--loop"],
        TimeSpan.FromSeconds(30));

    static ModelTools()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Bridge.Dispose();
    }

    private static string ResolveBridgePath()
    {
        // For TS2025+: TeklaBridge must run from the Tekla extensions folder so that
        // Tekla-generated (or manually created) exe.config loads installed DLLs with
        // the correct channel name (FileVersion 2025.0.52577.0 instead of NuGet 2025.0.0.0).
        var teklaBase = @"C:\TeklaStructures";
        if (Directory.Exists(teklaBase))
        {
            var extensionsBridge = Directory.GetDirectories(teklaBase)
                .Where(d => Version.TryParse(Path.GetFileName(d), out var v) && v.Major >= 2025)
                .OrderByDescending(d => Version.Parse(Path.GetFileName(d)))
                .Select(d => Path.Combine(d, "Environments", "common", "extensions", "svMCP", "TeklaBridge.exe"))
                .FirstOrDefault(File.Exists);
            if (extensionsBridge != null)
                return extensionsBridge;
        }

        return Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!,
            "bridge",
            "TeklaBridge.exe");
    }

    private static string RunBridge(params string[] args)
    {
        var total = Stopwatch.StartNew();
        if (args.Length == 0)
        {
            PerfTrace.Write("mcp", "run_bridge", total.ElapsedMilliseconds, "ok=false reason=no_command");
            return JsonSerializer.Serialize(new { error = "No bridge command specified" });
        }

        var command = args[0];

        if (!File.Exists(BridgePath))
        {
            PerfTrace.Write("mcp", command, total.ElapsedMilliseconds, $"ok=false reason=bridge_missing path={BridgePath}");
            return JsonSerializer.Serialize(new { error = $"TeklaBridge.exe not found at {BridgePath}" });
        }

        try
        {
            var result = Bridge.Send(command, args.Skip(1).ToArray());
            PerfTrace.Write("mcp", command, total.ElapsedMilliseconds, $"ok=true args={Math.Max(0, args.Length - 1)} resultBytes={result.Length}");
            return result;
        }
        catch (Exception ex)
        {
            PerfTrace.Write("mcp", command, total.ElapsedMilliseconds, $"ok=false errorType={ex.GetType().Name} message={ex.Message}");
            return JsonSerializer.Serialize(new
            {
                error = FormatBridgeError(ex)
            });
        }
    }

    // Relaxed escaping keeps Cyrillic marks/names readable for the MCP client instead of \uXXXX sequences.
    private static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string ToIndentedJson(JsonElement element)
        => JsonSerializer.Serialize(element, IndentedJsonOptions);

    /// <summary>
    /// Converts a raw bridge payload to tool output: bridge errors become "Error: ...",
    /// payloads that cannot be read become "Bridge error: ...".
    /// </summary>
    internal static string FormatBridgeResponse(
        string json,
        Func<JsonElement, string>? format = null,
        string? emptyArrayMessage = null)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (TryGetBridgeError(root, out var error))
                return HasErrorDetails(root) ? $"Error: {error}\n{ToIndentedJson(root)}" : $"Error: {error}";

            if (emptyArrayMessage != null && root.ValueKind == JsonValueKind.Array && root.GetArrayLength() == 0)
                return emptyArrayMessage;

            return format == null ? ToIndentedJson(root) : format(root);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return $"Bridge error: {json}";
        }
    }

    private static bool TryGetBridgeError(JsonElement root, out string error)
    {
        error = string.Empty;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("error", out var element) ||
            element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        error = element.GetString() ?? string.Empty;
        return error.Length > 0;
    }

    // Unhandled bridge exceptions carry a stack trace that is only useful in the bridge log;
    // everything else (layout conflicts, GUIDs, xs_system) helps the client react to the failure.
    private static bool HasErrorDetails(JsonElement root)
        => !root.TryGetProperty("stack", out _) && root.EnumerateObject().Skip(1).Any();

    private static string FormatBridgeError(Exception ex)
    {
        if (ex is InvalidDataException)
            return ex.Message;

        const string prefix = "TeklaBridge transport error: ";
        return ex.Message.StartsWith(prefix, StringComparison.Ordinal)
            ? ex.Message
            : prefix + ex.Message;
    }
}

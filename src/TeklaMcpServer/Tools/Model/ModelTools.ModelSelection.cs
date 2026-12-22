using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;

namespace TeklaMcpServer.Tools;

public static partial class ModelTools
{
    [McpServerTool, Description("Get properties of selected elements in Tekla model (GUID, name, profile, material, class, weight)")]
    public static string GetSelectedElementsProperties()
    {
        var json = RunBridge("get_selected_properties");
        return FormatBridgeResponse(json, emptyArrayMessage: "No parts selected. Please select elements in Tekla first.");
    }

    [McpServerTool, Description("Select elements in Tekla model by class number (Tekla class field)")]
    public static string SelectElementsByClass(
        [Description("Tekla class number, e.g. 1, 2, 99")] int classNumber)
    {
        var json = RunBridge("select_by_class", classNumber.ToString());
        return FormatBridgeResponse(json, root =>
        {
            var count = root.GetProperty("count").GetInt32();
            return $"Selected {count} elements with class {classNumber}.";
        });
    }

    [McpServerTool, Description("Get total weight of selected elements in kg")]
    public static string GetSelectedElementsTotalWeight()
    {
        var json = RunBridge("get_selected_weight");
        return FormatBridgeResponse(json, root =>
        {
            var totalWeight = root.GetProperty("totalWeight").GetDouble();
            var count = root.GetProperty("count").GetInt32();
            if (count == 0) return "No parts selected.";
            return $"Total weight of {count} selected parts: {totalWeight} kg";
        });
    }

    [McpServerTool, Description("Filter model objects by simple type (bolt, part, beam) or by Tekla filter expression criteria, and optionally select matches in Tekla")]
    public static string FilterModelObjectsByType(
        [Description("Object type (e.g. bolt, part, beam) or filter criteria like 'Part|PROFILE|IS_EQUAL|HEA300|AND;Part|CLASS|IS_EQUAL|3'")] string objectType,
        [Description("Select found objects in Tekla model. Default: true")] bool selectMatches = true)
    {
        if (string.IsNullOrWhiteSpace(objectType))
            return "Error: 'objectType' is required and cannot be empty.";

        var json = RunBridge("filter_model_objects", objectType, selectMatches ? "true" : "false");
        return FormatBridgeResponse(json, root =>
        {
            var count = root.ValueKind == JsonValueKind.Object && (root.TryGetProperty("Count", out var c) || root.TryGetProperty("count", out c)) ? c.GetInt32() : 0;
            if (count == 0)
                return $"No model objects found for type '{objectType}'.";

            return ToIndentedJson(root);
        });
    }
}

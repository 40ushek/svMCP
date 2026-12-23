using System.Collections.Generic;
using System.Text.Json;

namespace TeklaMcpServer.Api.Drawing;

public static class DrawingPropertyFilterParser
{
    public static List<DrawingPropertyFilter> Parse(string filtersJson)
    {
        var result = new List<DrawingPropertyFilter>();
        if (string.IsNullOrWhiteSpace(filtersJson))
            return result;

        try
        {
            using var doc = JsonDocument.Parse(filtersJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return result;

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var property = item.TryGetProperty("property", out var p)
                    ? ReadScalar(p)
                    : string.Empty;
                var value = item.TryGetProperty("value", out var v)
                    ? ReadScalar(v)
                    : string.Empty;
                var operatorName = item.TryGetProperty("operator", out var op)
                    ? ReadScalar(op)
                    : string.Empty;
                if (string.IsNullOrWhiteSpace(operatorName) && item.TryGetProperty("op", out op))
                    operatorName = ReadScalar(op);

                if (!string.IsNullOrWhiteSpace(property))
                {
                    result.Add(new DrawingPropertyFilter
                    {
                        Property = property,
                        Operator = string.IsNullOrWhiteSpace(operatorName) ? "equals" : operatorName,
                        Value = value
                    });
                }
            }
        }
        catch (JsonException)
        {
            result.Clear();
        }

        return result;
    }

    private static string ReadScalar(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Null => string.Empty,
        _ => element.ToString()
    };
}

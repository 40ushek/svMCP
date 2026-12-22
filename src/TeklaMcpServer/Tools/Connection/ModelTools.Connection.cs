using ModelContextProtocol.Server;
using System.ComponentModel;

namespace TeklaMcpServer.Tools;

public static partial class ModelTools
{
    [McpServerTool, Description("Check connection to running Tekla Structures instance")]
    public static string CheckConnection()
    {
        var json = RunBridge("check_connection");
        return FormatBridgeResponse(json, root =>
        {
            var model = root.GetProperty("modelName").GetString();
            var path = root.GetProperty("modelPath").GetString();
            return $"Connected. Model: {model}, Path: {path}";
        });
    }
}

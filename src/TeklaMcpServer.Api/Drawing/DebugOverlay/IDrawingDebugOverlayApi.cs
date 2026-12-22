namespace TeklaMcpServer.Api.Drawing;

public interface IDrawingDebugOverlayApi
{
    DrawingDebugOverlayResult DrawOverlay(string requestJson);
    DrawingDebugOverlayResult DrawOverlay(DrawingDebugOverlayRequest request);
    ClearDrawingDebugOverlayResult ClearOverlay(string? group);
}

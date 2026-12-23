using System.Collections.Generic;
using System.Linq;

namespace TeklaMcpServer.Api.Drawing.ViewLayout;

internal static class DrawingPackingEstimator
{
    public static bool FitsShelfPacking(IReadOnlyList<(double w, double h)> frames, double availableWidth, double availableHeight, double gap)
    {
        if (availableWidth <= 0 || availableHeight <= 0)
            return false;

        double curX = 0;
        double curY = availableHeight;
        double rowH = 0;

        foreach (var (w, h) in frames.OrderByDescending(f => f.h))
        {
            if (curX + w > availableWidth && curX > 0)
            {
                curX = 0;
                curY -= rowH + gap;
                rowH = 0;
            }

            if (w > availableWidth || curY - h < 0)
                return false;

            curX += w + gap;
            if (h > rowH)
                rowH = h;
        }

        return true;
    }
}

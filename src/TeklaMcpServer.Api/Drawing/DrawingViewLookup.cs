using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;

namespace TeklaMcpServer.Api.Drawing;

internal static class DrawingViewLookup
{
    /// <summary>Finds a top-level sheet view by drawing object id.</summary>
    internal static View? Find(Tekla.Structures.Drawing.Drawing drawing, int viewId)
    {
        var views = drawing.GetSheet().GetViews();
        while (views.MoveNext())
        {
            if (views.Current is View view && view.GetIdentifier().ID == viewId)
                return view;
        }

        return null;
    }
}

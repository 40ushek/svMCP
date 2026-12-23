using Tekla.Structures.Drawing;
using Tekla.Structures.DrawingInternal;

namespace TeklaMcpServer.Api.Drawing;

internal static class DrawingViewLookup
{
    /// <summary>Top-level sheet views, in Tekla order.</summary>
    internal static IEnumerable<View> Enumerate(Tekla.Structures.Drawing.Drawing drawing)
    {
        var views = drawing.GetSheet().GetViews();
        while (views.MoveNext())
        {
            if (views.Current is View view)
                yield return view;
        }
    }

    /// <summary>Finds a top-level sheet view by drawing object id.</summary>
    internal static View? Find(Tekla.Structures.Drawing.Drawing drawing, int viewId)
        => Enumerate(drawing).FirstOrDefault(view => view.GetIdentifier().ID == viewId);

    /// <summary>The view's scale; 1 when it has none or it cannot be read.</summary>
    internal static double ScaleOf(View view)
    {
        try { return view.Attributes?.Scale > 1e-9 ? view.Attributes.Scale : 1.0; }
        catch { return 1.0; }
    }
}

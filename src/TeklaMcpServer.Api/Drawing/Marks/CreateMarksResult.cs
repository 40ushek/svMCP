using System.Collections.Generic;

namespace TeklaMcpServer.Api.Drawing;

public sealed class CreateMarksResult
{
    public int CreatedCount { get; set; }
    public int SkippedCount { get; set; }
    public List<int> CreatedMarkIds { get; set; } = new List<int>();
    /// <summary>Marks that were inserted, but whose content/frame settings Tekla did not accept.</summary>
    public List<int> ModifyFailedMarkIds { get; set; } = new List<int>();
    /// <summary>Requested content attributes that are not supported and were left out.</summary>
    public List<string> UnsupportedAttributes { get; set; } = new List<string>();
    public bool? AttributesLoaded { get; set; }
}

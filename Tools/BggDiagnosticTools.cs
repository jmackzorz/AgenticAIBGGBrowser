using AgenticAIBGGBrowser.Bgg;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text;

namespace AgenticAIBGGBrowser.Tools;

[McpServerToolType]
public class BggDiagnosticTools(BggClient bgg)
{
    [McpServerTool, Description("Diagnose BGG API connectivity. Makes a raw HTTP request and returns the status code, response headers, and first 1000 characters of the response body so we can see exactly what BGG is returning.")]
    public async Task<string> diagnose_bgg(
        [Description("BGG username to test the collection endpoint with")] string username,
        CancellationToken ct = default)
    {
        return await bgg.DiagnoseCollectionAsync(username, ct);
    }
}

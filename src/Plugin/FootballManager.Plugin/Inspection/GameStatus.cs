using System.Text;
using FootballManager.Plugin.Data;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FootballManager.Plugin.Inspection;

internal static class GameStatus
{
    public static string Describe()
    {
        var output = new StringBuilder();
        output.AppendLine($"bridge: {Plugin.Name} {Plugin.Version}");
        output.AppendLine($"product: {Application.productName} {Application.version}");
        output.AppendLine($"unity: {Application.unityVersion}");
        output.AppendLine($"scene: {SceneManager.GetActiveScene().name}");
        output.AppendLine($"focused: {Application.isFocused}, runInBackground: {Application.runInBackground}");
        output.AppendLine($"frame: {Time.frameCount}");
        output.AppendLine($"uiDocuments: {UiDocuments.All().Count}");
        return output.ToString();
    }

    // The same facts as Describe, as JSON (/status?format=json), so a client doesn't have to parse the text.
    public static string DescribeJson()
    {
        return Json.Serialize(new Dictionary<string, object?>
        {
            ["bridge"] = new Dictionary<string, object?> { ["name"] = Plugin.Name, ["version"] = Plugin.Version },
            ["product"] = new Dictionary<string, object?> { ["name"] = Application.productName, ["version"] = Application.version },
            ["unity"] = Application.unityVersion,
            ["scene"] = SceneManager.GetActiveScene().name,
            ["focused"] = Application.isFocused,
            ["runInBackground"] = Application.runInBackground,
            ["frame"] = Time.frameCount,
            ["uiDocuments"] = UiDocuments.All().Count
        });
    }
}

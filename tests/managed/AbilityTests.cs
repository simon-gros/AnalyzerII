using AnalyzerII.Core.Abilities;
using System.Text;
using System.Text.Json;

internal static class AbilityTests
{
    public static int Run(List<string> failures)
    {
        var checks = 0;
        void Check(bool ok, string description)
        {
            checks++;
            if (!ok) failures.Add("Ability replay: " + description);
        }
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ability-demo.json"));
        var board = AbilityBoard.Load(Encoding.UTF8.GetBytes(json));
        void To(int i) { while (board.Position < i && board.Advance()) { } }
        Check(board.Count == 33 && board.Current.Recommendation == null, "initially blocked");
        To(1);
        Check(board.Current.Tiles[0] is { ObservedMs: 3000, EstimateMs: 2750 }, "observed versus projected");
        To(4);
        Check(board.Current is { Alert: "echo", Recommendation: "echo" }, "ready transition");
        To(5);
        Check(board.Current.Alert == null, "sustained readiness silent");
        To(8);
        Check(board.Current.Recommendation == null && board.Current.Tiles[1].Status == "Shared cooldown", "global block");
        To(12);
        Check(board.Current is { Alert: "pulse", Recommendation: "pulse" }, "priority conflict");
        board.Promote("echo");
        Check(board.Current is { Recommendation: "echo", Alert: null }, "priority edit without alert");
        To(16);
        Check(board.Current is { Recommendation: null, Alert: null } && board.Current.Tiles[0].Ready, "manual override");
        Check(board.Current.Tiles[2] is { Status: "Stale", Ready: false }, "stale state");
        To(20);
        Check(board.Current.Recommendation == null && board.Current.Tiles[0].Status == "Channeling", "channel blocks");
        To(32);
        Check(!board.Advance() && board.Position == 32, "bounded replay");
        board.Restart();
        Check(board.Position == 0 && board.Current.Alert == null && board.Current.Tiles[0].Id == "echo", "restart preserves order");
        var unknown = AbilityBoard.Load(Encoding.UTF8.GetBytes(json.Replace("\"manual\":false", "\"manual\":null")));
        for (int i = 0; i < 4; i++) unknown.Advance();
        Check(unknown.Current is { Recommendation: null, Alert: null }, "unknown activity fails closed");
        foreach (var bad in new[] { json.Replace("\"version\":1", "\"version\":2"), json.Replace("\"echo\"", "\"pulse\""),
            json.Replace("\"ready\":false", "\"ready\":true"), json.Replace("\"manual\":false,", ""),
            json.Replace("\"version\":1", "\"version\":1,\"version\":1"), json.Replace("\"estimateMs\":2750", "\"estimateMs\":9999") })
        {
            try { AbilityBoard.Load(Encoding.UTF8.GetBytes(bad)); Check(false, "malformed replay accepted"); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException) { Check(true, "rejected"); }
        }
        return checks;
    }
}

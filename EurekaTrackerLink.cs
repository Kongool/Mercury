using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;

namespace Mercury;

/// <summary>
/// Players share a notorious monster tracker from ffxiv-eureka.com by shouting its link, or just its id when
/// someone asks for the tracker. When one is shouted or yelled in the Eureka zone you are in, Mercury reads that tracker's kill times, so the NM tracker knows
/// what was killed before you arrived. It does this once per stay in an instance: after one tracker has given
/// kill times, later links are ignored until you leave. The site is sent nothing but the id from the link.
/// </summary>
public sealed class EurekaTrackerLink : IDisposable
{
    private const string Socket = "wss://ffxiv-eureka.com/socket/websocket?vsn=2.0.0";
    private const int MaxMessageBytes = 1 << 20;

    private static readonly Regex Link = new(@"ffxiv-eureka\.com/([A-Za-z0-9_-]{4,16})(?![A-Za-z0-9_/-])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // An id given without the link: six letters and digits standing alone.
    private static readonly Regex BareId = new(@"(?<![A-Za-z0-9_/.-])[A-Za-z0-9]{6}(?![A-Za-z0-9_/-]|\.[A-Za-z0-9])", RegexOptions.Compiled);

    // the site's own pages, which are not tracker ids
    private static readonly HashSet<string> Pages = new(StringComparer.OrdinalIgnoreCase) { "changelog", "local-tracker", "trackers", "logograms" };

    private readonly Dictionary<ushort, long> kills = new();   // FATE id -> unix seconds of the kill
    private readonly HashSet<string> tried = new();            // tracker ids already read this stay
    private readonly CancellationTokenSource disposed = new();
    private bool enabled;
    private bool busy;
    private int stay;                                          // bumped on leaving, so a late answer is dropped

    public EurekaTrackerLink() => Service.ChatGui.ChatMessage += this.OnChatMessage;

    /// <summary>The id of the tracker whose kill times are loaded for this stay, or null.</summary>
    public string? Source { get; private set; }

    /// <summary>When the loaded tracker says this NM was last killed (unix seconds), or null.</summary>
    public long? KilledUnix(ushort fateId) => this.kills.TryGetValue(fateId, out var t) ? t : null;

    /// <summary>Leaves this tracker unread for the rest of the stay.</summary>
    public void Ignore(string id) => this.tried.Add(id);

    public void Update(bool readLinks)
    {
        this.enabled = readLinks;
        if (EurekaNms.For(FieldZones.Current).Count > 0)
            return;

        // out of Eureka: the next instance starts afresh
        this.kills.Clear();
        this.tried.Clear();
        this.Source = null;
        this.stay++;
    }

    public void Dispose()
    {
        Service.ChatGui.ChatMessage -= this.OnChatMessage;
        this.disposed.Cancel();
        this.disposed.Dispose();
    }

    private void OnChatMessage(IHandleableChatMessage message)
    {
        if (!this.enabled || this.busy || this.Source is not null)
            return;
        if (message.LogKind is not (XivChatType.Shout or XivChatType.Yell))
            return;

        var zone = FieldZones.Current;
        if (EurekaNms.For(zone).Count == 0)
            return;

        var id = FindId(message.Message.ToString());
        if (id is null || !this.tried.Add(id))
            return;

        this.busy = true;
        var stay = this.stay;
        var cancel = this.disposed.Token;
        Task.Run(async () =>
        {
            Dictionary<int, long>? read = null;
            try
            {
                read = await Read(id, cancel);
            }
            catch (Exception e)
            {
                Service.Log.Warning(e, $"Could not read the Eureka tracker {id}.");
            }

            if (!cancel.IsCancellationRequested)
                await Service.Framework.RunOnFrameworkThread(() => this.Apply(id, zone, stay, read));
        });
    }

    // Keep the kill times that belong to this zone. A tracker for another zone, or one with nothing marked,
    // teaches nothing, so the next link shouted still gets a look.
    private void Apply(string id, FieldZone zone, int stay, Dictionary<int, long>? read)
    {
        this.busy = false;
        if (read is null || stay != this.stay)
            return;

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var inZone = EurekaNms.For(zone).Select(n => n.FateId).ToHashSet();
        foreach (var (trackerId, killedMs) in read)
        {
            var killed = killedMs / 1000;
            if (EurekaNms.FateOfTrackerId(trackerId) is { } fate && inZone.Contains(fate) && killed <= now + 60)
                this.kills[fate] = killed;
        }

        if (this.kills.Count == 0)
            return;

        this.Source = id;
        Service.ChatGui.Print($"[Mercury] Read {this.kills.Count} kill time{(this.kills.Count == 1 ? string.Empty : "s")} from the tracker linked in chat (ffxiv-eureka.com/{id}).");
    }

    // The tracker id in a chat message: the one in a link, else a bare id when it is the whole message or the
    // message talks about a tracker. A bare id has to look like one, so that ordinary six-letter words are left alone.
    private static string? FindId(string text)
    {
        var link = Link.Match(text);
        if (link.Success)
            return Pages.Contains(link.Groups[1].Value) ? null : link.Groups[1].Value;

        var aboutTracker = text.Contains("tracker", StringComparison.OrdinalIgnoreCase);
        foreach (Match bare in BareId.Matches(text))
        {
            if (LooksLikeId(bare.Value) && (aboutTracker || bare.Value.Length == text.Trim().Length))
                return bare.Value;
        }

        return null;
    }

    // Ids are random letters and digits, like E4QN7m: a letter with a digit, or lower case with a capital inside.
    private static bool LooksLikeId(string word)
        => word.Any(char.IsLetter) && (word.Any(char.IsDigit) || (word.Any(char.IsLower) && word.Skip(1).Any(char.IsUpper)));

    // Joins the tracker's channel the way the site's own page does and returns the kill times it is handed
    // (the site's NM number -> unix milliseconds), or null when there is no such tracker.
    private static async Task<Dictionary<int, long>?> Read(string id, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(Socket), timeout.Token);
        var join = Encoding.UTF8.GetBytes($"[\"1\",\"1\",\"instance:{id}\",\"phx_join\",{{}}]");
        await socket.SendAsync(new ArraySegment<byte>(join), WebSocketMessageType.Text, true, timeout.Token);

        var buffer = new byte[16 * 1024];
        using var text = new MemoryStream();
        while (socket.State == WebSocketState.Open)
        {
            text.SetLength(0);
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                if (part.MessageType == WebSocketMessageType.Close || text.Length + part.Count > MaxMessageBytes)
                    return null;
                text.Write(buffer, 0, part.Count);
            }
            while (!part.EndOfMessage);

            // each message is [join ref, ref, topic, event, payload]
            using var doc = JsonDocument.Parse(text.GetBuffer().AsMemory(0, (int)text.Length));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 5)
                continue;

            var payload = root[4];
            switch (root[3].GetString())
            {
                case "phx_reply" when payload.TryGetProperty("status", out var status) && status.GetString() != "ok":
                    return null;

                case "initial_payload":
                    var monsters = payload.GetProperty("data").GetProperty("attributes").GetProperty("notorious-monsters").GetString();
                    var kills = new Dictionary<int, long>();
                    using (var marked = JsonDocument.Parse(monsters ?? "{}"))
                    {
                        foreach (var nm in marked.RootElement.EnumerateObject())
                        {
                            if (int.TryParse(nm.Name, out var number) && nm.Value.ValueKind == JsonValueKind.Number && nm.Value.TryGetInt64(out var ms))
                                kills[number] = ms;
                        }
                    }

                    return kills;
            }
        }

        return null;
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Mercury;

/// <summary>
/// Puts the kill times Mercury knows for the Eureka zone you are in onto a new tracker at ffxiv-eureka.com, so
/// that its link can be shared. Nothing is sent until you ask for the tracker. From then on, every notorious
/// monster Mercury sees end is added to it, until you leave the instance. The site is sent the zone and the
/// kill times, nothing else.
/// </summary>
public sealed class EurekaTrackerExport : IDisposable
{
    private const string Api = "https://ffxiv-eureka.com/api/instances";
    private const string Socket = "wss://ffxiv-eureka.com/socket/websocket?vsn=2.0.0";
    private const int MaxMessageBytes = 1 << 20;
    private const int RetrySeconds = 30;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly FateTracker fates;
    private readonly EurekaTrackerLink link;
    private readonly Dictionary<int, long> sent = new();   // the site's NM number -> unix seconds last uploaded
    private readonly CancellationTokenSource disposed = new();
    private string? password;                              // lets Mercury, and nobody else, change the tracker
    private long checkedAt;
    private long retryAt;
    private int stay;                                      // bumped on leaving, so a late answer is dropped

    public EurekaTrackerExport(FateTracker fates, EurekaTrackerLink link)
    {
        this.fates = fates;
        this.link = link;
    }

    /// <summary>The id of the tracker made this stay, or null.</summary>
    public string? Id { get; private set; }

    /// <summary>True while Mercury is talking to the site.</summary>
    public bool Busy { get; private set; }

    /// <summary>True when the last attempt to reach the site failed.</summary>
    public bool Failed { get; private set; }

    /// <summary>Set when a tracker has just been made, for the window to copy its link once.</summary>
    public bool CopyLink { get; set; }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Makes the tracker and uploads what is known. Does nothing when there already is one.</summary>
    public void Create()
    {
        if (this.Id is null && !this.Busy && SiteZone(FieldZones.Current) != 0)
            this.Upload(this.Known(FieldZones.Current));
    }

    public void Update()
    {
        var zone = FieldZones.Current;
        if (SiteZone(zone) == 0)
        {
            // out of Eureka: the tracker belonged to the instance you left
            this.Id = null;
            this.password = null;
            this.sent.Clear();
            this.Failed = false;
            this.CopyLink = false;
            this.retryAt = 0;
            this.stay++;
            return;
        }

        var now = Now;
        if (this.Id is null || this.Busy || now == this.checkedAt || now < this.retryAt)
            return;

        this.checkedAt = now;
        var changed = this.Known(zone).Where(k => !this.sent.TryGetValue(k.Key, out var was) || was != k.Value).ToDictionary(k => k.Key, k => k.Value);
        if (changed.Count > 0)
            this.Upload(changed);
    }

    public void Dispose()
    {
        this.disposed.Cancel();
        this.disposed.Dispose();
    }

    // The site numbers the four zones in the order they were released.
    private static int SiteZone(FieldZone zone) => Array.IndexOf(FieldZones.EurekaZones, zone) + 1;

    // The newest kill time known for each NM of the zone that is still on cooldown: what Mercury saw end here,
    // or what a linked tracker said.
    private Dictionary<int, long> Known(FieldZone zone)
    {
        var now = Now;
        var known = new Dictionary<int, long>();
        foreach (var nm in EurekaNms.For(zone))
        {
            if (EurekaNms.TrackerIdOf(nm.FateId) is not { } number)
                continue;

            var killed = this.link.KilledUnix(nm.FateId);
            if (this.fates.NameOf(nm.FateId) is { } name && !this.fates.IsActive(name)
                && this.fates.LastActiveUnix(name) is { } seen && (killed is null || seen > killed))
                killed = seen;
            if (killed is { } k && now - k < nm.RespawnSeconds)
                known[number] = k;
        }

        return known;
    }

    private void Upload(Dictionary<int, long> kills)
    {
        this.Busy = true;
        var stay = this.stay;
        var zone = SiteZone(FieldZones.Current);
        var id = this.Id;
        var password = this.password;
        var cancel = this.disposed.Token;
        Task.Run(async () =>
        {
            var uploaded = false;
            try
            {
                if (id is null)
                    (id, password) = await CreateTracker(zone, cancel);
                await Send(id, password!, kills, cancel);
                uploaded = true;
            }
            catch (Exception e)
            {
                Service.Log.Warning(e, "Could not update the Eureka tracker at ffxiv-eureka.com.");
            }

            if (!cancel.IsCancellationRequested)
                await Service.Framework.RunOnFrameworkThread(() => this.Uploaded(stay, id, password, uploaded ? kills : null));
        });
    }

    private void Uploaded(int stay, string? id, string? password, Dictionary<int, long>? kills)
    {
        this.Busy = false;
        if (stay != this.stay)
            return;

        if (this.Id is null && id is not null)
        {
            this.Id = id;
            this.password = password;
            this.CopyLink = true;
            this.link.Ignore(id);   // your own tracker, shouted by you, teaches Mercury nothing
        }

        this.Failed = kills is null;
        if (kills is null)
        {
            this.retryAt = Now + RetrySeconds;
            return;
        }

        foreach (var (number, killed) in kills)
            this.sent[number] = killed;
    }

    // Asks the site for a new, empty tracker for the zone. It answers with the tracker's id and its password.
    private static async Task<(string Id, string Password)> CreateTracker(int zone, CancellationToken cancel)
    {
        var body = JsonSerializer.Serialize(new { data = new { type = "instances", attributes = new Dictionary<string, string> { ["zone-id"] = zone.ToString() } } });
        using var response = await Http.PostAsync(Api, new StringContent(body, Encoding.UTF8, "application/json"), cancel);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
        var data = doc.RootElement.GetProperty("data");
        var id = data.GetProperty("id").GetString();
        var password = data.GetProperty("attributes").GetProperty("password").GetString();
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(password))
            throw new InvalidDataException("The tracker site gave no id or password for the new tracker.");
        return (id, password);
    }

    // Joins the tracker's channel with its password, the way the site's own page does, sets each kill time and
    // waits until the site shows them all. Throws when it doesn't.
    private static async Task Send(string id, string password, Dictionary<int, long> kills, CancellationToken cancel)
    {
        if (kills.Count == 0)
            return;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        var topic = $"instance:{id}";
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(Socket), timeout.Token);
        await SendFrame(socket, new object[] { "1", "1", topic, "phx_join", new { password } }, timeout.Token);

        var buffer = new byte[16 * 1024];
        using var text = new MemoryStream();
        var joined = false;
        while (true)
        {
            // each message is [join ref, ref, topic, event, payload]
            using var doc = await Receive(socket, buffer, text, timeout.Token);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() < 5)
                continue;

            var payload = root[4];
            switch (root[3].GetString())
            {
                case "phx_reply" when !joined:
                    if (!payload.TryGetProperty("status", out var status) || status.GetString() != "ok")
                        throw new InvalidDataException($"The tracker site refused the tracker {id}.");
                    joined = true;
                    var next = 2;
                    foreach (var (number, killed) in kills)
                        await SendFrame(socket, new object[] { "1", (next++).ToString(), topic, "set_kill_time", new { id = number, time = killed * 1000 } }, timeout.Token);
                    break;

                // the site announces the tracker's whole list after every change
                case "payload" when joined && Shows(payload, kills):
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
                    return;
            }
        }
    }

    // Whether the tracker's list, as the site announced it, holds every one of these kill times.
    private static bool Shows(JsonElement payload, Dictionary<int, long> kills)
    {
        if (!payload.TryGetProperty("data", out var data) || !data.TryGetProperty("attributes", out var attributes)
            || !attributes.TryGetProperty("notorious-monsters", out var monsters) || monsters.ValueKind != JsonValueKind.String)
            return false;

        using var marked = JsonDocument.Parse(monsters.GetString() ?? "{}");
        return kills.All(k => marked.RootElement.TryGetProperty(k.Key.ToString(), out var time)
            && time.ValueKind == JsonValueKind.Number && time.TryGetInt64(out var ms) && ms == k.Value * 1000);
    }

    private static Task SendFrame(ClientWebSocket socket, object[] frame, CancellationToken cancel)
        => socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(frame)), WebSocketMessageType.Text, true, cancel);

    private static async Task<JsonDocument> Receive(ClientWebSocket socket, byte[] buffer, MemoryStream text, CancellationToken cancel)
    {
        text.SetLength(0);
        WebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancel);
            if (part.MessageType == WebSocketMessageType.Close || text.Length + part.Count > MaxMessageBytes)
                throw new IOException("The tracker site closed the connection.");
            text.Write(buffer, 0, part.Count);
        }
        while (!part.EndOfMessage);

        return JsonDocument.Parse(text.GetBuffer().AsMemory(0, (int)text.Length));
    }
}

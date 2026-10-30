using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Server.Logging;

namespace Server.Gtuo;

/// <summary>
///     The voice link (GTUO.md 7.9): a loopback port the voice broker on the voice host connects to, one broker at a
///     time. Requests go out and lines come back as JSON, one object per line. All socket work runs off the
///     game loop; what arrives is handed to the loop with Core.LoopContext.Post (repos/ModernUO/CLAUDE.md,
///     rules 3 and 10), and what the loop sends goes through a channel a writer task drains.
/// </summary>
public static class VoiceLink
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(VoiceLink));

    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static TcpListener _listener;

    // The current broker's outgoing lines: set by the link's thread, read by the loop (the one sanctioned
    // volatile hand-off).
    private static volatile Channel<string> _outgoing;

    public static bool Connected => _outgoing != null;

    public static void Start(string host, int port)
    {
        try
        {
            _listener = new TcpListener(IPAddress.Parse(host), port);
            _listener.Start();
        }
        catch (Exception ex)
        {
            logger.Error(ex, "GTUO: the voice link could not listen on {Host}:{Port}", host, port);
            return;
        }

        new Thread(AcceptLoop) { IsBackground = true, Name = "GTUO voice link" }.Start();
        logger.Information("GTUO: voice link listening on {Host}:{Port}", host, port);
    }

    /// <summary>Queues a message for the broker. False when no broker is connected.</summary>
    public static bool Send(object message)
    {
        var channel = _outgoing;
        return channel != null && channel.Writer.TryWrite(JsonSerializer.Serialize(message, message.GetType(), Options));
    }

    private static void AcceptLoop()
    {
        while (true)
        {
            TcpClient client;

            try
            {
                client = _listener.AcceptTcpClient();
            }
            catch (Exception)
            {
                return;
            }

            Serve(client);
        }
    }

    // One broker until it disconnects; a second one waits in the backlog meanwhile.
    private static void Serve(TcpClient client)
    {
        client.NoDelay = true;
        var stream = client.GetStream();
        var channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        var writer = Task.Run(() => DrainAsync(channel, stream));
        _outgoing = channel;
        Core.LoopContext.Post(() => logger.Information("GTUO: voice broker connected"));

        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (reader.ReadLine() is { } line)
            {
                BrokerMessage message;

                try
                {
                    message = JsonSerializer.Deserialize<BrokerMessage>(line, Options);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (message != null)
                {
                    Core.LoopContext.Post(() => Talkers.Safe(() => Talkers.OnBrokerMessage(message), "broker message"));
                }
            }
        }
        catch (IOException)
        {
        }
        finally
        {
            _outgoing = null;
            channel.Writer.TryComplete();
            writer.Wait(1000);
            client.Close();
            Core.LoopContext.Post(() => Talkers.Safe(Talkers.OnBrokerLost, "broker lost"));
        }
    }

    private static async Task DrainAsync(Channel<string> channel, NetworkStream stream)
    {
        try
        {
            await foreach (var line in channel.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                await stream.WriteAsync(bytes).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // The reader's side notices the broken connection and cleans up.
        }
    }
}

/// <summary>Server → broker: one line to answer, in a persona (GTUO.md 7.1, 7.10 layer 4).</summary>
public sealed class TalkRequest
{
    public string T { get; set; } = "talk";
    public int Id { get; set; }
    public string Conv { get; set; }
    public string Name { get; set; }
    public string Card { get; set; }
    public string Scene { get; set; }
    public string[][] History { get; set; }
    public string Player { get; set; }
    public string Sees { get; set; }

    // "talk" (a player spoke) or "chat" (another townsperson did), and who: for the broker's logs only.
    public string Kind { get; set; }
    public string Speaker { get; set; }

    // The actions this townsperson can carry out (Talkers.ActionsFor): the broker's grammar offers only
    // these, so the model can't start one the server would drop. A grammar that offered every action to
    // everyone made the model's words follow wherever it led: "give_quest" forced the one quest there is, and
    // a nosy walker announced a lost pet of its own (Carrick, 2026-10-19). Absent: every action, as before.
    public string[] Actions { get; set; }

    // Who rules now (Thrones.Realm): the holders of Lord British's throne and Mondain's sanctum.
    public string Realm { get; set; }

    // What the townsperson remembers, oldest first, each with how long ago (7.5).
    public string[] Memories { get; set; }
}

/// <summary>
///     Server → broker: what the townsperson keeps from an exchange that just ended (7.5). Answered with
///     "recalled": one line naming who, or nothing.
/// </summary>
public sealed class RecallRequest
{
    public string T { get; set; } = "recall";
    public int Id { get; set; }
    public string Name { get; set; }
    public string Card { get; set; }
    public string Speaker { get; set; }
    public string Player { get; set; }
    public string Answer { get; set; }
}

/// <summary>
///     Server → broker: a note of what a townsperson did and why (Trace.cs), written to the broker's log on
///     the voice host, stamped with its clock as it arrives. Never answered; an older broker drops it as a request it
///     doesn't know.
/// </summary>
public sealed class TraceMessage
{
    public string T { get; set; } = "trace";
    public string Kind { get; set; }
    public string Npc { get; set; }
    public uint Serial { get; set; }
    public string Who { get; set; }
    public string Text { get; set; }
}

/// <summary>Broker → server: a clause to speak, the finished answer (with its action), or an error.</summary>
public sealed class BrokerMessage
{
    public string T { get; set; }
    public int Id { get; set; }
    public string Text { get; set; }
    public string Action { get; set; }

    // How the line heard left the townsperson feeling toward its speaker (Tempers.cs): calm, annoyed, angry,
    // furious or afraid; absent from an older broker.
    public string Mood { get; set; }

    // Toward whom a heated mood is (talk.gbnf): "speaker", or "others" (those they were told of, who wronged the
    // speaker or them). Absent from an older broker, and then taken as toward the speaker, as before.
    public string MoodAt { get; set; }

    // A fact the townsperson will remember, when the answer flagged one.
    public string Remember { get; set; }
}

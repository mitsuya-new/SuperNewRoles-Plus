using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using SuperNewRoles.Modules;
using UnityEngine.Networking;

namespace SuperNewRoles.RequestInGame;

public enum RequestInGameType
{
    Bug,
    Question,
    Request,
    Thanks,
    Other,
}
public class RequestInGameManager
{
    public class Thread
    {
        public string thread_id { get; }
        public string title { get; }
        public string first_message { get; }
        public DateTime created_at { get; }
        public DateTime updated_at { get; }
        public bool unread { get; }
        public bool isSafetyNotice { get; }
        public IReadOnlyList<DateTime> safetyEvents { get; }
        public StatusData currentStatus { get; }
        public Thread(string thread_id, string title, string first_message, string created_at, bool unread, string status, string color, string mark, string updated_at = null, bool isSafetyNotice = false, IReadOnlyList<DateTime> safetyEvents = null)
        {
            this.thread_id = thread_id;
            this.title = title;
            this.first_message = first_message;
            this.created_at = ParseThreadTime(created_at, DateTime.UtcNow);
            this.updated_at = ParseThreadTime(updated_at, this.created_at);
            this.unread = unread;
            this.isSafetyNotice = isSafetyNotice;
            this.safetyEvents = safetyEvents ?? Array.Empty<DateTime>();
            // 何もなかったら黄緑色●のオープン表記
            this.currentStatus = new StatusData(status, string.IsNullOrEmpty(color) ? "#32CD32" : color, string.IsNullOrEmpty(mark) ? "●" : mark);
        }
    }
    public abstract class MessageBase
    {
        public virtual string message_id { get; }
        public virtual DateTime created_at { get; }
        public MessageBase(string message_id, string created_at)
        {
            this.message_id = message_id;
            this.created_at = DateTime.Parse(created_at);
        }
    }
    public struct StatusData
    {
        public string status { get; }
        public string color { get; }
        public string mark { get; }
        public StatusData(string status, string color, string mark)
        {
            this.status = status;
            this.color = color;
            this.mark = mark;
        }
    }
    public class Message : MessageBase
    {
        public string content { get; }
        public string sender { get; }
        public Message(string message_id, string created_at, string content, string sender) : base(message_id, created_at)
        {
            this.content = content;
            this.sender = sender;
        }
    }
    private static DateTime ParseThreadTime(string raw, DateTime fallback)
    {
        // RequestInGame API は naive UTC（末尾 Z なし）を返すことがある。ローカル時刻扱いすると受信箱の時系列が崩れる。
        if (!string.IsNullOrEmpty(raw) &&
            DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsed))
            return parsed.UtcDateTime;
        return fallback;
    }

    public static bool Available => true;
    public const string PlayerSender = "player";
    private static string _token;

    private static string ReadToken(bool create)
    {
        if (_token != null) return _token;
        try
        {
            string path = Path.Combine(SuperNewRolesPlugin.SecretDirectory, "PlusReportInbox.token");
            if (File.Exists(path))
            {
                string saved = File.ReadAllText(path).Trim();
                return System.Text.RegularExpressions.Regex.IsMatch(saved, @"\A[0-9a-f]{64}\z") ? _token = saved : null;
            }
            if (!create) return null;
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, token);
            return _token = token;
        }
        catch (Exception ex)
        {
            Logger.Warning($"Could not load the report inbox ({ex.GetType().Name}).");
            return null;
        }
    }

    public static IEnumerator GetThreads(Action<List<Thread>> callback, bool unreadOnly = false) =>
        Request(unreadOnly ? "?unread=1" : "", null, false, (_, rows) =>
        {
            var threads = new List<Thread>();
            if (rows is List<object> entries)
            {
                foreach (var entry in entries)
                {
                    if (entry is not Dictionary<string, object> row) continue;
                    threads.Add(new Thread(Field(row, "id"), Field(row, "title"), Field(row, "first_message"),
                        Field(row, "created_at"), Field(row, "unread") == "1", "", null, null));
                }
            }
            callback(threads);
        });

    public static IEnumerator GetMessages(string thread_id, Action<List<MessageBase>> callback)
    {
        if (!Guid.TryParseExact(thread_id, "D", out _))
        {
            callback(null);
            yield break;
        }
        yield return Request("/" + thread_id, null, false, (_, rows) =>
        {
            if (rows is not List<object> entries)
            {
                callback(null);
                return;
            }
            var messages = new List<MessageBase>();
            // The report form already displays the opening message above the replies.
            foreach (var entry in System.Linq.Enumerable.Skip(entries, 1))
            {
                if (entry is not Dictionary<string, object> row) continue;
                string sender = Field(row, "author") == "support" ? "SNR+ Support" : PlayerSender;
                messages.Add(new Message(Field(row, "id"), Field(row, "created_at"), Field(row, "content"), sender));
            }
            callback(messages);
        });
    }

    public static IEnumerator SendMessage(string thread_id, string text, Action<bool> callback)
    {
        text = text?.Trim() ?? "";
        if (!Guid.TryParseExact(thread_id, "D", out _) || text.Length is < 3 or > 4000) return Reject(callback);
        return Request("/" + thread_id, new() { ["content"] = text }, false, (ok, _) => callback(ok));
    }

    public static IEnumerator SendReport(string description, string title, string type, Action<bool> callback)
    {
        title = title?.Trim() ?? "";
        description = description?.Trim() ?? "";
        if (title.Length is < 3 or > 120 || description.Length is < 10 or > 4000 ||
            !Enum.TryParse(type, out RequestInGameType category) || !Enum.IsDefined(typeof(RequestInGameType), category))
            return Reject(callback);
        return SendValidatedReport(category, title, description, callback);
    }

    private static IEnumerator SendValidatedReport(RequestInGameType category, string title, string description, Action<bool> callback)
    {
        var body = new Dictionary<string, object> { ["category"] = category.ToString(), ["title"] = title, ["content"] = description };
        if (category == RequestInGameType.Bug)
        {
            string log = SNRLogListener.Instance?.GetLogText();
            if (!string.IsNullOrWhiteSpace(log))
                body["diagnostic_log"] = PrepareDiagnosticLog(log);
        }
        yield return Request("", body, true, (ok, _) => callback(ok));
    }

    private static string PrepareDiagnosticLog(string log)
    {
        const int maxLength = 16000;
        int start = Math.Max(0, log.Length - maxLength);
        if (start > 0)
        {
            int newline = log.IndexOf('\n', start);
            start = newline >= 0 ? newline + 1 : log.Length;
        }
        string sanitized = System.Text.RegularExpressions.Regex.Replace(log[start..],
            @"(?im)^[^\r\n]*(?:\bbearer\s+|\b(?:token|password|secret|api[_ -]?key)\s*[:=])[^\r\n]*",
            "[redacted]");
        return sanitized.Length <= maxLength ? sanitized : sanitized[^maxLength..];
    }

    private static IEnumerator Reject(Action<bool> callback)
    {
        callback(false);
        yield break;
    }

    public static IEnumerator hasNotifications(Action<bool> callback) =>
        GetThreads(threads => callback(threads.Count > 0), unreadOnly: true);

    private static string Field(Dictionary<string, object> row, string name) => row.GetValueOrDefault(name)?.ToString() ?? "";

    private static IEnumerator Request(string path, Dictionary<string, object> body, bool create, Action<bool, object> callback)
    {
        string token = ReadToken(create);
        if (token == null)
        {
            callback(false, null);
            yield break;
        }
        var request = new UnityWebRequest(RoomDirectoryProtocol.DefaultEndpoint + "/reports" + path, body == null ? "GET" : "POST");
        try
        {
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = 15;
            request.redirectLimit = 0;
            request.SetRequestHeader("Authorization", "Bearer " + token);
            if (body != null)
            {
                var eos = DestroyableSingleton<EOSManager>.InstanceExists ? EOSManager.Instance : null;
                string puid = eos != null ? eos.ProductUserId : null;
                if (!string.IsNullOrWhiteSpace(puid))
                {
                    byte[] identity = Encoding.UTF8.GetBytes("snr-plus-report-puid:" + puid.Trim().ToLowerInvariant());
                    request.SetRequestHeader("X-SNR-Player-Key", Convert.ToHexString(SHA256.HashData(identity)).ToLowerInvariant());
                }
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonParser.Serialize(body)));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Logger.Warning($"Report service request failed (HTTP {request.responseCode}).");
                callback(false, null);
                yield break;
            }
            object result;
            try { result = JsonParser.Parse(request.downloadHandler.text); }
            catch (Exception)
            {
                callback(false, null);
                yield break;
            }
            callback(true, result);
        }
        finally
        {
            request.Dispose();
        }
    }
}

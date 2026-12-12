using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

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
        public abstract MessageType MsgType { get; }
        public virtual string message_id { get; }
        public virtual DateTime created_at { get; }
        public MessageBase(string message_id, string created_at)
        {
            this.message_id = message_id;
            this.created_at = DateTime.Parse(created_at);
        }
    }
    public enum MessageType
    {
        normal,
        status,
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
    public class StatusUpdate : MessageBase
    {
        public override MessageType MsgType => MessageType.status;
        public StatusData status { get; }
        public StatusUpdate(string message_id, string created_at, string status, string color, string mark) : base(message_id, created_at)
        {
            this.status = new StatusData(status, color, mark);
        }
    }
    public class Message : MessageBase
    {
        public override MessageType MsgType => MessageType.normal;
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

    public static bool Available => false;
    public const string StatusUpdater = "StatusUpdater";

    public static IEnumerator GetOrCreateToken(Action<string> callback, bool createIfMissing = true)
    {
        callback?.Invoke(null);
        yield break;
    }

    public static IEnumerator GetThreads(Action<List<Thread>> callback, bool unreadOnly = false)
    {
        callback?.Invoke(new List<Thread>());
        yield break;
    }

    public static IEnumerator GetMessages(string thread_id, Action<List<MessageBase>> callback)
    {
        callback?.Invoke(new List<MessageBase>());
        yield break;
    }

    public static IEnumerator SendMessage(string thread_id, string text, Action<bool> callback)
    {
        callback?.Invoke(false);
        yield break;
    }

    public static IEnumerator SendReport(string description, string title, string type, Dictionary<string, string> additionalInfo, Action<bool> callback, Action<float> progressCallback = null)
    {
        callback?.Invoke(false);
        yield break;
    }

    public static IEnumerator hasNotifications(Action<bool> callback)
    {
        callback?.Invoke(false);
        yield break;
    }
}
using Microsoft.AspNetCore.SignalR;
using MiusicMaster.Models;

namespace MiusicMaster.Services;

public partial class RoomManager
{
    public (string Code, ChatMessage Message) PlaySound(string connectionId, SoundClip clip)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (!room.Participants.Contains(me) || !room.SoundsEnabled)
                throw new HubException("Os sons estão desativados nesta sala.");
            var now = DateTimeOffset.UtcNow;
            if (room.NextSounds.GetValueOrDefault(me.PersonId) > now)
                throw new HubException("Aguarde 15 segundos entre seus efeitos sonoros.");
            if (now - room.LastSoundAt < TimeSpan.FromSeconds(3))
                throw new HubException("Aguarde três segundos entre efeitos na sala.");
            room.LastSoundAt = now;
            Room.SetDeadline(room.NextSounds, me.PersonId, now.AddSeconds(15));
            var message = ParticipantNotice(room, me, $"reproduziu {clip.Emoji} {clip.Label ?? clip.Name}");
            return (room.Code, message);
        }
    }

    public Room SetSounds(string connectionId, bool enabled)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            if (room.HostId != me.Id) throw new HubException("Somente o host pode fazer isso.");
            room.SoundsEnabled = enabled;
            return room;
        }
    }
    private static void ReleaseMessage(Room room, ChatMessage message)
    {
        room.MessageVotes.Remove(message.Id);
        room.PollVotes.Remove(message.Id);
        if (message.ImageId is Guid id && room.ChatImages.Remove(id, out var file)) file.Dispose();
    }

    private static string[]? FindMentions(Room room, string text)
    {
        if (!text.Contains('@')) return null;
        var ids = new HashSet<string>();
        var people = room.Participants.OrderByDescending(p => p.Name.Length).ToArray();
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '@' || (i > 0 && !char.IsWhiteSpace(text[i - 1]))) continue;
            foreach (var person in people)
            {
                var end = i + 1 + person.Name.Length;
                if (!text.AsSpan(i + 1).StartsWith(person.Name, StringComparison.OrdinalIgnoreCase)
                    || (end < text.Length && !char.IsWhiteSpace(text[end]) && !char.IsPunctuation(text[end]))) continue;
                foreach (var match in people.Where(p => p.Name.Equals(person.Name, StringComparison.OrdinalIgnoreCase)))
                    ids.Add(match.Id);
                i = end - 1;
                break;
            }
        }
        return ids.Count == 0 ? null : ids.ToArray();
    }

    public (string Code, ChatMessage Message) CreatePoll(string connectionId, string? question, string[]? options)
    {
        var choices = options?.Select(s => s?.Trim() ?? "").ToArray();
        if (string.IsNullOrWhiteSpace(question) || question.Length > 150 ||
            choices is not { Length: >= 2 and <= 5 } || choices.Any(o => o.Length is 0 or > 60) ||
            choices.Distinct(StringComparer.OrdinalIgnoreCase).Count() != choices.Length)
            throw new HubException("Escreva uma pergunta e de 2 a 5 opções diferentes.");
        return SendMessage(connectionId, question, null, poll: new ChatPoll(choices, new int[choices.Length]));
    }

    public (string Code, ChatMessage Message) UpdatePoll(string connectionId, long id, int? option)
    {
        var (room, me) = Require(connectionId);
        lock (room.Sync)
        {
            int index = room.Messages.FindIndex(m => m.Id == id);
            if (!room.Participants.Contains(me) || index < 0 || room.Messages[index].Poll is not { Closed: false } poll)
                throw new HubException("Esta enquete não está mais aberta.");
            var message = room.Messages[index];
            if (option is int choice)
            {
                if (choice < 0 || choice >= poll.Options.Length) throw new HubException("Opção inválida.");
                if (!room.PollVotes.TryGetValue(id, out var votes)) room.PollVotes[id] = votes = new();
                var counts = (int[])poll.Counts.Clone();
                var previous = votes.GetValueOrDefault(me.PersonId, -1);
                if (previous >= 0) counts[previous]--;
                if (previous == choice) votes.Remove(me.PersonId);
                else
                {
                    votes[me.PersonId] = choice;
                    counts[choice]++;
                }
                poll = poll with { Counts = counts };
            }
            else
            {
                if (message.AuthorId != me.Id) throw new HubException("Só quem criou a enquete pode encerrá-la.");
                poll = poll with { Closed = true };
                room.PollVotes.Remove(id);
            }
            var updated = message with { Poll = poll, Revision = message.Revision + 1 };
            room.Messages[index] = updated;
            return (room.Code, updated);
        }
    }

    public (Room Room, Participant Sender) BeginImage(HttpRequest request)
    {
        var room = MediaRoom(request) ?? throw new HubException("Entre na sala para enviar imagens.");
        var token = Guid.Parse(request.Headers["X-Media-Token"].ToString());
        lock (room.Sync)
        {
            var sender = room.Participants.Find(p => p.MediaToken == token)
                ?? throw new HubException("Você saiu da sala.");
            var now = DateTimeOffset.UtcNow;
            if (now - sender.LastImageAt < TimeSpan.FromSeconds(3))
                throw new HubException("Aguarde 3 segundos entre imagens.");
            sender.LastImageAt = now;
            return (room, sender);
        }
    }

    public Participant? MediaCreator(HttpRequest request)
    {
        var room = MediaRoom(request);
        if (room == null || !Guid.TryParse(request.Headers["X-Media-Token"], out var token)) return null;
        lock (room.Sync) return room.Participants.Find(p => p.MediaToken == token);
    }
}

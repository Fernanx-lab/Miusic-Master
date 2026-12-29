namespace MiusicMaster.Models;

// Cada bit representa um dos sete personagens ou uma das duas caixas de som. Nenhum clique é persistido.
public record DancePulse(int Index, long Revision, long ElapsedMs, long RemainingMs, string? OnlySender);

public sealed class DanceFloor
{
    public const int Count = 9;
    private readonly Dancer[] _dancers = Enumerable.Range(0, Count).Select(_ => new Dancer()).ToArray();
    private int _pending;

    private sealed class Dancer
    {
        public long Start, End, Revision;
        public string? OnlySender;
    }

    // Sob o lock da sala. A primeira chamada abre uma janela para agrupar toques simultâneos.
    public bool Tap(string participantId, int mask)
    {
        if (mask <= 0 || mask >= (1 << Count)) return false;
        var now = Environment.TickCount64;
        for (var i = 0; i < Count; i++)
        {
            var bit = 1 << i;
            if ((mask & bit) == 0) continue;
            var dancer = _dancers[i];
            if (now >= dancer.End) dancer.Start = now;
            dancer.End = now + 1900;
            dancer.Revision++;
            if ((_pending & bit) == 0) dancer.OnlySender = participantId;
            else if (dancer.OnlySender != participantId) dancer.OnlySender = null;
        }
        bool schedule = _pending == 0;
        _pending |= mask;
        return schedule;
    }

    public DancePulse[] Snapshot(bool flush = false)
    {
        var now = Environment.TickCount64;
        List<DancePulse> pulses = [];
        for (var i = 0; i < Count; i++)
        {
            var dancer = _dancers[i];
            if (now >= dancer.End || (flush && (_pending & (1 << i)) == 0)) continue;
            pulses.Add(new(i, dancer.Revision, now - dancer.Start, dancer.End - now, dancer.OnlySender));
        }
        if (flush) _pending = 0;
        return pulses.ToArray();
    }

    public void Stop()
    {
        _pending = 0;
        foreach (var dancer in _dancers) dancer.End = 0;
    }
}

using System.Globalization;
using Ollo.Machines;

namespace Ollo.Live.Agenda;

/// <summary>
/// One recording's live agenda, in memory with its <see cref="LiveSession"/>: what the page set (on or off, project,
/// type, the event's end, Wrap up), the items the live checks found or moved, your keeps and dismissals, and the last
/// catch-up. <see cref="LiveChecks"/> fills it each tick; <see cref="View"/> is what every live answer carries.
/// </summary>
public sealed class LiveAgenda
{
    /// <summary>How long before the event's end "Not discussed yet" is emphasised.</summary>
    public static readonly TimeSpan WrapUpBefore = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private readonly List<AgendaEntry> _entries = [];
    private int _next;
    private bool _on = true;
    private bool _talkNotes = true;
    private bool _wrapUp;
    private string? _project;
    private string? _type;
    private DateTimeOffset? _endsAt;
    private ProjectMemory _memory = ProjectMemory.None;
    private IReadOnlyList<TypeSection> _sections = [];
    private string? _sectionsFor = "";
    private LiveCatchUp? _catchUp;

    /// <summary>The project the recording is filed under (the Brief's), or null: whether it keeps its meetings local decides where the live checks go.</summary>
    public string? ProjectKey
    {
        get
        {
            lock (_gate)
                return _project;
        }
    }

    public bool On
    {
        get
        {
            lock (_gate)
                return _on;
        }
    }

    public void Apply(AgendaSettings settings)
    {
        lock (_gate)
        {
            _on = settings.On ?? _on;
            _talkNotes = settings.TalkNotes ?? _talkNotes;
            _wrapUp = settings.WrapUp ?? _wrapUp;
            if (settings.SetsProject && !string.Equals(_project, settings.ProjectKey, StringComparison.Ordinal))
            {
                // Filed elsewhere (or nowhere): the last project's Brief and memory go at once, so nothing of it is
                // shown or asked about with this recording any more, whichever model the new project routes to.
                _project = settings.ProjectKey;
                _memory = ProjectMemory.None;
                _entries.RemoveAll(e => string.Equals(e.Kind, AgendaKinds.Brief, StringComparison.Ordinal));
            }
            if (settings.SetsType)
                _type = settings.MeetingType;
            if (settings.SetsEnd)
                _endsAt = settings.EndsAt;
        }
    }

    /// <summary>The project whose memory is still to be read, or null when it is read (or there is none).</summary>
    internal string? MemoryToRead
    {
        get
        {
            lock (_gate)
                return _project is not null && !string.Equals(_memory.ProjectKey, _project, StringComparison.Ordinal) ? _project : null;
        }
    }

    internal ProjectMemory Memory
    {
        get
        {
            lock (_gate)
                return _project is not null && string.Equals(_memory.ProjectKey, _project, StringComparison.Ordinal) ? _memory : ProjectMemory.None;
        }
    }

    /// <summary>The project's memory is in: its Brief's open items replace the ones of any project picked before.</summary>
    internal void SetMemory(ProjectMemory memory)
    {
        lock (_gate)
        {
            if (!string.Equals(memory.ProjectKey, _project, StringComparison.Ordinal))
                return;
            _memory = memory;
            _entries.RemoveAll(e => string.Equals(e.Kind, AgendaKinds.Brief, StringComparison.Ordinal));
            foreach (var item in memory.Brief.OpenItems.DistinctBy(i => i.Text.Trim(), StringComparer.OrdinalIgnoreCase))
                _entries.Add(new AgendaEntry
                {
                    Id = NewId(AgendaKinds.Brief), Kind = AgendaKinds.Brief, Text = item.Text, Status = AgendaKinds.Open, Probability = 1, Owner = item.Owner,
                    From = new EarlierMeetingRef(item.Sha256, item.Title, item.Date), Project = memory.ProjectKey,
                });
        }
    }

    /// <summary>The meeting type whose sections are still to be found, or null when they are (General has none).</summary>
    internal (bool Due, string? Type) SectionsToRead()
    {
        lock (_gate)
            return (!string.Equals(_sectionsFor, _type, StringComparison.Ordinal), _type);
    }

    internal void SetSections(string? type, IReadOnlyList<TypeSection> sections)
    {
        lock (_gate)
        {
            _sectionsFor = type;
            _sections = sections;
        }
    }

    internal IReadOnlyList<TypeSection> Sections
    {
        get
        {
            lock (_gate)
                return _sections;
        }
    }

    internal string Add(AgendaEntry entry)
    {
        lock (_gate)
        {
            var added = new AgendaEntry
            {
                Id = NewId(entry.Kind), Kind = entry.Kind, Text = entry.Text, At = entry.At, Status = entry.Status, Owner = entry.Owner, Section = entry.Section,
                From = entry.From, Now = entry.Now, Probability = entry.Probability, Run = entry.Run, Lines = entry.Lines, Before = entry.Before,
            };
            _entries.Add(added);
            return added.Id;
        }
    }

    /// <summary>Whether a card for this earlier item is already up (or was dismissed).</summary>
    internal bool Shows(string kind, EarlierMeetingRef from, string text)
    {
        lock (_gate)
            return _entries.Exists(e => string.Equals(e.Kind, kind, StringComparison.Ordinal) && e.From == from && string.Equals(e.Text, text, StringComparison.Ordinal));
    }

    /// <summary>The items of one kind the checks still follow, as copies to read outside the lock.</summary>
    internal IReadOnlyList<AgendaEntry> Following(string kind, Func<AgendaEntry, bool> still)
    {
        lock (_gate)
            return _entries.Where(e => string.Equals(e.Kind, kind, StringComparison.Ordinal) && !e.Dismissed && still(e)).ToList();
    }

    /// <summary>Changes an item under the lock; false when there is no such item.</summary>
    internal bool Change(string id, Action<AgendaEntry> change)
    {
        lock (_gate)
        {
            if (_entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)) is not { } entry)
                return false;
            change(entry);
            return true;
        }
    }

    /// <summary>
    /// Keeps or dismisses an item; a dismissed one is no longer shown. Answers what the label records (the run whose
    /// decision made or moved it), null when there is no such item, and a null run for an item no decision made (a
    /// Brief item not checked yet).
    /// </summary>
    public (string Kind, string Status, long? Run)? Judge(string id, bool keep)
    {
        lock (_gate)
        {
            if (_entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)) is not { } entry)
                return null;
            entry.Kept = keep;
            entry.Dismissed = !keep;
            return (entry.Kind, entry.Status, entry.Run);
        }
    }

    public LiveCatchUp? CatchUp
    {
        get
        {
            lock (_gate)
                return _catchUp;
        }
        internal set
        {
            lock (_gate)
                _catchUp = value;
        }
    }

    /// <summary>Starts a catch-up unless one is pending; false when one is.</summary>
    internal bool AskCatchUp(double from, double to)
    {
        lock (_gate)
        {
            if (_catchUp is { Pending: true })
                return false;
            _catchUp = new LiveCatchUp { From = from, To = to, Pending = true };
            return true;
        }
    }

    public LiveAgendaView View(Func<string, string> fix, DateTimeOffset now, IReadOnlyList<LiveLine> lines)
    {
        lock (_gate)
        {
            var wrapUp = _wrapUp || (_endsAt is { } end && now >= end - WrapUpBefore);
            var view = new LiveAgendaView
            {
                On = _on, TalkNotes = _talkNotes, ProjectKey = _project, MeetingType = _type, EndsAt = _endsAt, WrapUp = wrapUp,
                Questions = [], Brief = [], Actions = [], Decisions = [], Sections = [], Recalls = [], NotDiscussed = [], CatchUp = _catchUp,
            };
            return _on ? Filled(view, fix, lines) : view;
        }
    }

    private LiveAgendaView Filled(LiveAgendaView view, Func<string, string> fix, IReadOnlyList<LiveLine> lines)
    {
        var shown = _entries.Where(e => !e.Dismissed).ToList();
        List<AgendaItem> Of(string kind, Func<IEnumerable<AgendaEntry>, IEnumerable<AgendaEntry>> order) =>
            order(shown.Where(e => string.Equals(e.Kind, kind, StringComparison.Ordinal))).Select(e => e.View(fix)).ToList();
        static bool IsOpen(AgendaEntry e) => string.Equals(e.Status, AgendaKinds.Open, StringComparison.Ordinal);
        return view with
        {
            Questions = Of(AgendaKinds.Question, q => q.Where(IsOpen).Concat(q.Where(e => !IsOpen(e)).OrderByDescending(e => e.StatusAt))),
            Brief = Of(AgendaKinds.Brief, b => b.Where(e => !string.Equals(e.Status, AgendaKinds.Done, StringComparison.Ordinal))
                .Concat(b.Where(e => string.Equals(e.Status, AgendaKinds.Done, StringComparison.Ordinal)).OrderByDescending(e => e.StatusAt))),
            Actions = Of(AgendaKinds.Action, a => a),
            Decisions = Of(AgendaKinds.Decision, d => d),
            Sections = _sections.Select(s => new AgendaSection(s.Name, Of(AgendaKinds.Section, x => x.Where(e => string.Equals(e.Section, s.Name, StringComparison.Ordinal))))).ToList(),
            Recalls = shown.Where(e => e.Kind is AgendaKinds.Recall or AgendaKinds.Reversal).Reverse().Select(e => e.View(fix)).ToList(),
            NotDiscussed = shown.Where(e => (e.Kind is AgendaKinds.Brief or AgendaKinds.Question) && IsOpen(e)).OrderBy(e => e.Kind is AgendaKinds.Question).Select(e => e.View(fix)).ToList(),
            Talk = TalkTime.Of(lines, _talkNotes),
        };
    }

    private string NewId(string kind) => string.Create(CultureInfo.InvariantCulture, $"{kind[0]}{++_next}");
}

using System.Globalization;
using Ollo.Context;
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
    private ContextBrief? _waiting;
    private bool _waitingDue = true;
    private readonly HashSet<string> _filing = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, IReadOnlyList<PastMeeting>> _past = new Dictionary<string, IReadOnlyList<PastMeeting>>(StringComparer.Ordinal);
    private bool _pastDue = true;
    private MeetingEvent? _event;
    private IReadOnlyList<PreparedItem> _prepared = [];
    private bool _preparedDue;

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
                // What waits on you is read again for the new project: never for one that keeps its meetings local.
                _waiting = null;
                _waitingDue = true;
                // So is what earlier meetings said: which projects' meetings may show depends on this one.
                SetPastLocked(new Dictionary<string, IReadOnlyList<PastMeeting>>(StringComparer.Ordinal));
                _pastDue = true;
                _prepared = [];
                _preparedDue = false;
            }
            if (settings.SetsType)
                _type = settings.MeetingType;
            if (settings.SetsEnd)
                _endsAt = settings.EndsAt;
            if (settings.SetsEvent)
                _event = settings.Event;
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

    /// <summary>Whether what waits on you is still to be read, and for which project (whether it keeps local decides if it may be).</summary>
    internal (bool Due, string? Project) WaitingToRead()
    {
        lock (_gate)
            return (_waitingDue, _project);
    }

    /// <summary>
    /// What waits on you, read for <paramref name="project"/>; null for a project that keeps local (nothing is asked, and
    /// nothing shown). Ignored when the recording was filed elsewhere meanwhile. A brief with a source that failed is
    /// read again (<see cref="ContextSources.BriefFor"/> later, when the sources' copy runs out).
    /// </summary>
    internal void SetWaiting(string? project, ContextBrief? brief)
    {
        lock (_gate)
        {
            if (!string.Equals(project, _project, StringComparison.Ordinal))
                return;
            _waiting = brief;
            _waitingDue = brief is { Problems.Count: > 0 };
            _preparedDue = brief is { Items.Count: > 0 };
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
                Ref = entry.Ref, Card = entry.Card,
                Past = entry.Kind is AgendaKinds.Context && entry.Ref is { } key ? _past.GetValueOrDefault(key, []) : [],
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

    /// <summary>Whether this issue or pull request is already on the agenda (or was dismissed): each is looked up once a meeting.</summary>
    internal bool ShowsRef(string key)
    {
        lock (_gate)
            return _entries.Exists(e => string.Equals(e.Kind, AgendaKinds.Context, StringComparison.Ordinal) && string.Equals(e.Ref, key, StringComparison.Ordinal));
    }

    /// <summary>A context item's reference (<c>owner/repo#n</c>, as first named) and card, by item id; null when there is no such item or it has no card yet.</summary>
    internal (string Ref, Ollo.Context.ContextCard? Card)? ContextItem(string id)
    {
        lock (_gate)
            return _entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal) && string.Equals(e.Kind, AgendaKinds.Context, StringComparison.Ordinal)) is { } entry
                ? (entry.Text, entry.Card)
                : null;
    }

    /// <summary>A context item's live working sessions, by item id; empty when there is no such item.</summary>
    internal IReadOnlyList<Ollo.Context.CardSession> CardSessions(string id)
    {
        lock (_gate)
            return _entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal) && string.Equals(e.Kind, AgendaKinds.Context, StringComparison.Ordinal))?.Sessions ?? [];
    }

    /// <summary>The calendar event's title, when the page sent one.</summary>
    internal string? EventTitle()
    {
        lock (_gate)
            return _event?.Title;
    }

    /// <summary>The issues and pull requests named in the meeting and not dismissed (<c>owner/repo#n</c>), latest first.</summary>
    internal IReadOnlyList<string> ContextRefs()
    {
        lock (_gate)
            return _entries.Where(e => e.Kind is AgendaKinds.Context && !e.Dismissed).Reverse().Select(e => e.Text).ToList();
    }

    /// <summary>
    /// An action or decision as it would be filed: its kind, text (as heard: corrections are applied by the caller),
    /// status, the lines it was raised in and where it was filed already; null for no such item, or one of another kind.
    /// </summary>
    internal (string Kind, string Text, string Status, string? Lines, IReadOnlyList<Ollo.Context.FiledWork> Filed)? WorkItem(string id)
    {
        lock (_gate)
            return _entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal) && e.Kind is AgendaKinds.Action or AgendaKinds.Decision) is { } entry
                ? (entry.Kind, entry.Text, entry.Status, entry.Lines, entry.Filed.ToList())
                : null;
    }

    /// <summary>
    /// Starts filing an item to one source: false when it was filed there already, or is being filed there now (a
    /// second click), so the same item never goes to the same source twice. <see cref="EndFiling"/> ends it.
    /// </summary>
    internal bool StartFiling(string id, string source)
    {
        lock (_gate)
        {
            if (_entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)) is not { } entry || entry.Filed.Exists(f => string.Equals(f.Source, source, StringComparison.Ordinal)))
                return false;
            return _filing.Add(id + "\n" + source);
        }
    }

    /// <summary>Ends filing an item to a source: with what it became, or null when it failed (it may be tried again).</summary>
    internal void EndFiling(string id, string source, Ollo.Context.FiledWork? filed)
    {
        lock (_gate)
        {
            _filing.Remove(id + "\n" + source);
            if (filed is not null)
                _entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal))?.Filed.Add(filed);
        }
    }

    /// <summary>Whether what earlier meetings said is still to be read, and for which project (<see cref="LivePast.Load"/>).</summary>
    internal (bool Due, string? Project) PastToRead()
    {
        lock (_gate)
            return (_pastDue, _project);
    }

    /// <summary>What earlier meetings said, read for <paramref name="project"/>: every card gets its own. Ignored when the recording was filed elsewhere meanwhile.</summary>
    internal void SetPast(string? project, IReadOnlyDictionary<string, IReadOnlyList<PastMeeting>> past)
    {
        lock (_gate)
        {
            if (!string.Equals(project, _project, StringComparison.Ordinal))
                return;
            SetPastLocked(past);
            _pastDue = false;
        }
    }

    private void SetPastLocked(IReadOnlyDictionary<string, IReadOnlyList<PastMeeting>> past)
    {
        _past = past;
        foreach (var e in _entries.Where(e => e.Kind is AgendaKinds.Context && e.Ref is not null))
            e.Past = e.Ref is { } key ? past.GetValueOrDefault(key, []) : [];
    }

    /// <summary>What waits on you on an issue or pull request with no card yet: what the meeting may mean without its number.</summary>
    internal IReadOnlyList<BriefItem> Unnamed()
    {
        lock (_gate)
            return (_waiting?.Items ?? [])
                .Where(i => i.Ref is { } r && !_entries.Exists(e => e.Kind is AgendaKinds.Context && string.Equals(e.Ref, r.Key, StringComparison.Ordinal)))
                .ToList();
    }

    /// <summary>The id of the suggested card for this reference (<see cref="ContextRef.Key"/>), if one is up.</summary>
    internal string? SuggestedFor(string key)
    {
        lock (_gate)
            return _entries.Find(e => e.Kind is AgendaKinds.Context && e.Status is AgendaKinds.Suggested && !e.Dismissed && string.Equals(e.Ref, key, StringComparison.Ordinal))?.Id;
    }

    /// <summary>Confirms a suggested card: true when it was one (it is then looked up); false for any other item.</summary>
    internal bool Confirm(string id)
    {
        lock (_gate)
        {
            if (_entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal) && e.Kind is AgendaKinds.Context && e.Status is AgendaKinds.Suggested) is not { } entry)
                return false;
            entry.Status = AgendaKinds.Looking;
            return true;
        }
    }

    /// <summary>The repositories (<c>owner/repo</c>, lower case) its project's earlier meetings named, from what was read of the past.</summary>
    internal IReadOnlySet<string> ProjectRepositories()
    {
        lock (_gate)
            return _project is null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : _past.Where(p => p.Value.Any(m => string.Equals(m.ProjectKey, _project, StringComparison.Ordinal)))
                    .Select(p => ContextRef.Parse(p.Key)?.Repository ?? "")
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What waits on you, once read and not prepared yet, for <see cref="SetPrepared"/>; null when there is nothing to prepare.</summary>
    internal (string? Project, IReadOnlyList<BriefItem> Items)? PreparedToRead()
    {
        lock (_gate)
            return _preparedDue && _waiting is { } waiting ? (_project, waiting.Items) : null;
    }

    /// <summary>What waits on you about the meeting's repositories, with their cards. Ignored when the recording was filed elsewhere meanwhile.</summary>
    internal void SetPrepared(string? project, IReadOnlyList<PreparedItem> prepared)
    {
        lock (_gate)
        {
            if (!string.Equals(project, _project, StringComparison.Ordinal))
                return;
            _prepared = prepared;
            _preparedDue = false;
        }
    }

    /// <summary>The meeting so far for the live checks (<see cref="MeetingMemory"/>), from the items not dismissed; null when there is nothing yet.</summary>
    internal string? SoFar(string? gist) => SoFar(gist, ProjectKey);

    /// <summary>
    /// The meeting so far, only while the recording is still filed under <paramref name="routedFor"/>, the project the
    /// model was chosen for: null once it moved, so one project's past never reaches a model chosen for another.
    /// </summary>
    internal string? SoFar(string? gist, string? routedFor)
    {
        lock (_gate)
            return !string.Equals(_project, routedFor, StringComparison.Ordinal) ? null : MeetingMemory.Write(_entries.Where(e => !e.Dismissed).ToList(), _sections.Select(s => s.Name).ToList(), gist, _project, new MeetingBefore(_event, _prepared));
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
    /// Keeps or dismisses an item; a dismissed one is no longer shown. False when there is no such item. Which you chose
    /// is not recorded anywhere else.
    /// </summary>
    public bool Judge(string id, bool keep)
    {
        lock (_gate)
        {
            if (_entries.Find(e => string.Equals(e.Id, id, StringComparison.Ordinal)) is not { } entry)
                return false;
            entry.Kept = keep;
            entry.Dismissed = !keep;
            return true;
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
                Questions = [], Brief = [], Actions = [], Decisions = [], Sections = [], Recalls = [], Context = [], NotDiscussed = [], Waiting = [], CatchUp = _catchUp,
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
            Context = shown.Where(e => e.Kind is AgendaKinds.Context).Reverse().Select(e => e.View(fix)).ToList(),
            NotDiscussed = shown.Where(e => (e.Kind is AgendaKinds.Brief or AgendaKinds.Question) && IsOpen(e)).OrderBy(e => e.Kind is AgendaKinds.Question).Select(e => e.View(fix)).ToList(),
            Waiting = Waiting(),
            Talk = TalkTime.Of(lines, _talkNotes),
        };
    }

    /// <summary>What waits on you, each marked discussed once its issue or pull request has a card on the agenda.</summary>
    private List<AgendaWaiting> Waiting() =>
        (_waiting?.Items ?? [])
            .Select(i =>
            {
                var card = i.Ref is { } target
                    ? _entries.Find(e => string.Equals(e.Kind, AgendaKinds.Context, StringComparison.Ordinal) && string.Equals(e.Ref, target.Key, StringComparison.Ordinal)
                        && e.Status is not AgendaKinds.Suggested)
                    : null;
                return AgendaWaiting.Of(i, discussed: card is not null, card is { Dismissed: false } ? card.Id : null);
            })
            .ToList();

    private string NewId(string kind) => string.Create(CultureInfo.InvariantCulture, $"{kind[0]}{++_next}");
}

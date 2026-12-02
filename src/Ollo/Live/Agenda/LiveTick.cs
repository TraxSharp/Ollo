using Ollo.Trains.Live.Tag;

namespace Ollo.Live.Agenda;

/// <summary>One tick's reading of a session: the window the checks read, where its newest lines start, and them in short.</summary>
internal sealed record LiveTick(LiveSession Session, LiveWindow Window, double At, string Said);

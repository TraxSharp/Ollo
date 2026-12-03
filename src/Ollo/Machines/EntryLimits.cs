using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

public static class EntryLimits
{
    public const int Title = 120;
    public const int Tags = 20;
    public const int Tag = 30;
    public const int Notes = 20_000;
    public const int Done = 100;
    public const int Speakers = 30;
    public const int SpeakerName = 60;
    public const int Marks = 200;
    public const int Mark = 2000;
    public const int Reviewed = 300;
    public const int Filed = 300;
}

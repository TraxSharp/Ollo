using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Settings;

/// <summary>Every setting the app is running with, for the page's Settings view. Read-only: settings live in its environment.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "app", Description = "The settings the app is running with (secrets only as set or not)")]
public class SettingsTrain : ServiceTrain<SettingsInput, SettingsView>, ISettingsTrain
{
    protected override Task<Either<Exception, SettingsView>> Junctions() => Chain<ReadSettings>().Resolve();
}

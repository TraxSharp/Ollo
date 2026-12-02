using System.Text.Json;

namespace Ollo.PageTests.Support;

/// <summary>
/// Scripts that run before the page's own, in every frame it loads: what stands in for the browser's print dialog and
/// the apps a link opens, and (for a scenario in the Mac app) for the Mac app's side of the page's bridge. Each records
/// what the page asked for in <c>window.olloScenario</c>, for the steps to read and answer.
/// </summary>
public static class StandIns
{
    /// <summary>
    /// The browser's side: <c>window.print()</c> is recorded instead of opening a dialog nobody can close, and a link to
    /// another app (mailto:, things:, omnifocus:, todoist:) is recorded instead of handed to the system.
    /// </summary>
    public const string Browser = """
        (() => {
          const seen = { printed: [], opened: [], posted: [] };
          Object.defineProperty(window, "olloScenario", { value: seen });
          window.print = () => { seen.printed.push(document.title); };
          window.addEventListener("click", (e) => {
            const a = e.target instanceof Element ? e.target.closest("a[href]") : null;
            if (!a || /^(https?|blob):/i.test(a.href)) return;
            seen.opened.push(a.href);
            e.preventDefault();
          }, true);
        })();
        """;

    /// <summary>
    /// The Mac app's side, as mac/Sources/Ollo/MainWindow.swift sets it up before the page runs (handOver): the key and
    /// the recording choice in <c>window.olloApp</c> and <c>window.olloRecording</c>, the key kept out of the page's
    /// storage, and <c>window.webkit.messageHandlers.ollo</c>, which takes the page's messages as WebKit does (a copy of
    /// plain data). The app answers by calling <c>window.olloCalendarNow</c> and <c>window.olloRemindersDone</c> when the
    /// page has set them, as the steps do; nothing here sets them.
    /// </summary>
    public static string MacApp(string userKey) => $$"""
        (() => {
          Object.defineProperty(window, "olloApp", { value: Object.freeze({ userKey: {{JsonSerializer.Serialize(userKey)}}, systemAudio: false }) });
          window.olloRecording = { mic: "", call: "none" };
          try { window.localStorage.removeItem("ollo.userKey"); } catch {}
          const setItem = Storage.prototype.setItem;
          Storage.prototype.setItem = function (name, value) {
            if (name === "ollo.userKey") return;
            return setItem.call(this, name, value);
          };
          const posted = window.olloScenario.posted;
          window.webkit = { messageHandlers: { ollo: { postMessage: (message) => { posted.push(JSON.parse(JSON.stringify(message))); } } } };
        })();
        """;
}

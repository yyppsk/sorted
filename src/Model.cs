using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Reflection;
using System.Threading;
using System.Windows.Media;

namespace Sorted {
    static class App {
        public const string Name = "Sorted";
        /// <summary>From the VERSION file. A build that isn't a release says so after a plus sign, as in 0.1.0-beta.1+local.</summary>
        public static readonly string Version = ((AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(typeof(App).Assembly, typeof(AssemblyInformationalVersionAttribute))).InformationalVersion;
    }

    public enum Group { Routine, Check, Unclear }

    public enum Outcome { None, Waiting, Held, Asking, Downloading, Installing, Updated, NeedsRestart, WasOpen, Failed, Stopped, NoPermission }

    public class Notifier : INotifyPropertyChanged {
        public event PropertyChangedEventHandler PropertyChanged;
        /// <summary>An empty name tells WPF that every property may have changed.</summary>
        protected void Changed(string name = "") {
            var h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>One app with an update: what winget knows, where it was sorted, and how the update went.</summary>
    public class AppItem : Notifier {
        public string Id { get; set; }
        public string Name { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        /// <summary>Installed for everyone on this PC, so updating it needs admin rights.</summary>
        public bool AllUsers;
        public string Folder = "";
        public IList<string> ProductCodes = new string[0];

        public Group Group;
        public string Why { get; set; }
        /// <summary>False when winget's own list leaves this update out.</summary>
        public bool Listed = true;

        public ImageSource Icon { get; set; }
        public bool HasIcon { get { return Icon != null; } }
        public string Letter { get { return string.IsNullOrEmpty(Name) ? "?" : Name.Substring(0, 1).ToUpperInvariant(); } }
        public bool HasWhy { get { return !string.IsNullOrEmpty(Why); } }

        /// <summary>Tells the window that a tick changed.</summary>
        public Action Ticked;
        bool selected;
        public bool Selected {
            get { return selected; }
            set { if (selected == value) return; selected = value; Changed("Selected"); if (Ticked != null) Ticked(); }
        }

        bool skipped;
        /// <summary>The user chose not to see this update. Its row folds away, but stays ready to come back.</summary>
        public bool Skipped { get { return skipped; } set { if (skipped == value) return; skipped = value; Changed("Skipped"); Changed("Live"); } }
        public bool Live { get { return !skipped; } }
        public string MoreName { get { return "More for " + Name; } }

        /// <summary>Asks winget where this version's release notes are. Empty when nobody can tell.</summary>
        public Func<string> FindNotes;
        /// <summary>The web page that says what's new, or empty.</summary>
        public string Notes = "";

        /// <summary>This one goes from the newer version in <see cref="From"/> back to the older one in <see cref="To"/>.</summary>
        public bool Back;
        /// <summary>The newest version there is, which is left alone after going back.</summary>
        public string Newest = "";
        /// <summary>The older version's installer doesn't say whether it is for one user or for everyone.</summary>
        public bool AnyScope;

        Outcome outcome;
        public Outcome Outcome { get { return outcome; } set { if (outcome != value) { percent = -1; step = Ready; canSkip = false; } if (value != Outcome.Downloading && value != Outcome.Stopped) LetGo = false; outcome = value; Changed(); } }
        const string Ready = "Getting ready";
        int percent = -1; string step = Ready;
        /// <summary>Takes in how the download goes. True when there is something new to show.</summary>
        public bool Downloaded(DownloadState s) {
            if (outcome != Outcome.Downloading) return false;
            if (canSkip != s.CanSkip) { canSkip = s.CanSkip; Changed("CanSkip"); }
            var next = LetGo ? "Skipping" : s.Percent >= 0 ? (s.Stalled ? "Download stalled at " : "Downloading, ") + s.Percent + "%" : s.Connecting ? (s.Stalled ? "Still connecting" : "Connecting") : s.Started ? "Downloading" : Ready;
            if (next == step) return false;
            step = next; percent = s.Percent; Changed("Note"); return true;
        }
        bool canSkip;
        /// <summary>The user chose to go on without this app while it was downloading. It stays in the list for another time.</summary>
        public bool LetGo { get; private set; }
        public bool CanSkip { get { return outcome == Outcome.Downloading && canSkip && !LetGo; } }
        public string SkipName { get { return "Skip " + Name + " for now"; } }
        public void Skip() { LetGo = true; step = "Skipping"; percent = -1; Changed(); }

        /// <summary>How much of this app's update is done, from 0 to 1. Installers don't say how far they are.</summary>
        public double Part { get { return outcome == Outcome.Installing ? 0.6 : outcome == Outcome.Downloading && percent > 0 ? 0.1 + 0.005 * percent : 0.1; } }
        /// <summary>A plain reason when the update failed.</summary>
        public string Problem = "";
        /// <summary>winget's own last words, kept for the summary.</summary>
        public string Detail = "";
        bool finished;
        /// <summary>True once the run is over and this row belongs to the summary.</summary>
        public bool Finished { get { return finished; } set { finished = value; Changed(); } }

        /// <summary>The installed version in words: winget writes "&lt; 3.14.7" when it only knows a limit.</summary>
        public string FromText { get { return (From ?? "").StartsWith("< ") ? "Before " + From.Substring(2) : (From ?? "").StartsWith("> ") ? "After " + From.Substring(2) : From; } }

        /// <summary>What a screen reader says for a row in the list.</summary>
        public string Spoken { get { return Name + ", " + FromText + " to " + To + (HasWhy ? ". " + Why : ""); } }
        /// <summary>Windows gives no version at all, so nobody can tell whether an update did anything.</summary>
        public bool Unknown { get { return Rules.Numbers(From) == null && !(From ?? "").StartsWith("<") && !(From ?? "").StartsWith(">"); } }
        public string RetryName { get { return "Try " + Name + " again"; } }
        public bool CanRetry {
            get { return Finished && (Outcome == Outcome.WasOpen || Outcome == Outcome.Failed || Outcome == Outcome.NoPermission || Outcome == Outcome.Stopped && LetGo); }
        }
        public string Note {
            get {
                switch (Outcome) {
                    case Outcome.Held: return "Close it to " + (Back ? "go back" : "update");
                    case Outcome.Asking: return "Waiting for permission";
                    case Outcome.Downloading: return step;
                    case Outcome.Installing: return "Installing";
                    case Outcome.Updated: return FromText + " \u2192 " + To;
                    case Outcome.NeedsRestart: return "Restart to finish";
                    case Outcome.WasOpen: return Finished ? "Close it first" : "Skipped because it\u2019s open";
                    case Outcome.Failed: return Problem;
                    case Outcome.NoPermission: return "Needs permission";
                    case Outcome.Stopped: return "Skipped";
                    default: return "Waiting";
                }
            }
        }
        /// <summary>Which colour the note uses: soft, accent or warn.</summary>
        public string Tone {
            get {
                switch (Outcome) {
                    case Outcome.Asking: case Outcome.Downloading: case Outcome.Installing: return "accent";
                    case Outcome.Held: case Outcome.NeedsRestart: case Outcome.WasOpen: case Outcome.Failed: case Outcome.NoPermission: return "warn";
                    default: return "soft";
                }
            }
        }
        /// <summary>Which mark ends the row: tick, run, warn or none.</summary>
        public string Mark {
            get { return CanRetry || Outcome == Outcome.Asking ? "none" : Outcome == Outcome.Updated ? "tick" : Tone == "accent" ? "run" : Tone == "warn" ? "warn" : "none"; }
        }
        public bool Dim { get { return Outcome == Outcome.None || Outcome == Outcome.Waiting || Outcome == Outcome.Stopped; } }
    }

    public class CheckResult {
        public List<AppItem> Items = new List<AppItem>();
        /// <summary>Set when the check failed. A failed check must never look like "up to date".</summary>
        public string Problem;
    }

    /// <summary>Whether an app can go back to an earlier version. Either <see cref="App"/> is ready for a run, or <see cref="Problem"/> says why not.</summary>
    public class BackPlan { public AppItem App; public string Problem; }

    public class UpgradeResult {
        public Outcome Outcome;
        public string Problem = "";
        public string Detail = "";
    }

    /// <summary>Everything the window needs from the outside world, so tests can stand in for winget.</summary>
    public interface IEngine {
        CheckResult Check();
        /// <summary>Gets admin rights for the rest of the run, starting with this app. False when the user says no.</summary>
        bool Elevate(List<AppItem> apps);
        /// <summary>True when the user already gave permission for every run.</summary>
        bool AsksOnce { get; }
        /// <summary>Turns that on, which makes Windows ask, or off. False when the user says no.</summary>
        bool AskOnce(bool on);
        bool IsOpen(AppItem app);
        /// <summary>Waits until one of these apps is closed, and returns it. Null when it took too long, or when <paramref name="enough"/> is set.</summary>
        AppItem WaitForClose(List<AppItem> apps, WaitHandle enough);
        /// <summary>Finds out whether an installed app can go back to this version. Changes nothing.</summary>
        BackPlan PlanBack(string id, string name, string version);
        /// <param name="download">Hears about the download now and then, and once at the end.</param>
        UpgradeResult Upgrade(AppItem app, Action<Outcome> phase, Action<DownloadState> download);
        /// <summary>Lets go of the app that is downloading now. Its update then ends as <see cref="Outcome.Stopped"/>, unless it's too late.</summary>
        void Skip();
        /// <summary>Lets go of admin rights at the end of a run.</summary>
        void EndRun();
    }
}

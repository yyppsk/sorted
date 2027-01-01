using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Sorted {
    public enum Badge { None, Busy, Good, Heads }

    /// <summary>The words and buttons at the top of a page. An empty label means there is no such button.</summary>
    public class Top : Notifier {
        public Badge Badge { get; private set; }
        public string Head { get; private set; }
        public string Sub { get; private set; }
        /// <summary>The line under the headline needs attention.</summary>
        public bool Warns { get; private set; }
        public string Main { get; private set; }
        public bool MainOn { get; private set; }
        public string Second { get; private set; }
        public bool SecondOn { get; private set; }

        public void Set(Badge badge, string head, string sub, string main = "", string second = "", bool mainOn = true, bool secondOn = true, bool warns = false) {
            Badge = badge; Head = head; Sub = sub; Main = main; Second = second; MainOn = mainOn && main != ""; SecondOn = secondOn && second != ""; Warns = warns;
            Changed();
        }
    }

    /// <summary>One of the three groups on Home.</summary>
    public class Tile : Notifier {
        const int MostIcons = 4;

        public Tile(Group group) { Group = group; Icons = new List<AppItem>(); }

        public Group Group { get; private set; }
        public string Title { get { return Session.TitleOf(Group); } }
        public string Count { get; private set; }
        public string Text { get; private set; }
        public bool Warns { get; private set; }
        /// <summary>There is something to see behind it.</summary>
        public bool On { get; private set; }
        public List<AppItem> Icons { get; private set; }
        public string More { get; private set; }
        public string Spoken { get { return Title + ", " + (On ? Count + ". " : "") + Text; } }

        public void Set(List<AppItem> apps, bool known, bool checking) {
            int n = apps.Count;
            On = n > 0; Warns = On && Group != Group.Routine;
            Count = known ? n.ToString() : "\u2013";
            Text = !known ? checking ? "Checking" : "Not checked yet" : n == 0 ? "None waiting" : Group == Group.Routine ? "Nothing special to know" : Group == Group.Check ? (n == 1 ? "It has a note to read" : "Each has a note to read") : "Left alone unless you tick them";
            More = n > MostIcons ? "+" + (n - MostIcons) : "";
            foreach (var name in new[] { "Count", "Text", "Warns", "On", "More", "Spoken" }) Changed(name);
            var icons = apps.Take(MostIcons).ToList();
            if (!icons.SequenceEqual(Icons)) { Icons = icons; Changed("Icons"); }
        }
    }

    /// <summary>One group of updates that can be opened and closed.</summary>
    public class Section : Notifier {
        readonly Action<bool> remember; bool open;

        public Section(Group group, List<AppItem> items, bool open, Action<bool> remember) { Group = group; Items = items; this.open = open; this.remember = remember; }

        public Group Group { get; private set; }
        /// <summary>Every app in the group. Skipped ones stay here, folded away, so they can come back.</summary>
        public List<AppItem> Items { get; private set; }
        List<AppItem> Live { get { return Items.Where(a => a.Live).ToList(); } }
        public bool Any { get { return Items.Any(a => a.Live); } }
        public string Title { get { return Session.TitleOf(Group); } }
        public bool Warns { get { return Group != Group.Routine; } }
        public bool Open { get { return open; } set { if (open == value) return; open = value; remember(value); Changed("Open"); Refresh(); } }

        int Picked { get { return Live.Count(a => a.Selected); } }
        public string Count {
            get { int n = Live.Count; return Picked == 0 ? n.ToString() : Picked == n ? n + " selected" : Picked + " of " + n + " selected"; }
        }
        public string Summary { get { return Session.Names(Live, 3); } }
        public string Spoken { get { return Title + ", " + Count; } }

        /// <summary>Only Routine can be ticked in one go. Anything riskier is chosen one at a time.</summary>
        public bool CanAll { get { return open && !Warns; } }
        public string AllLabel { get { return Picked > 0 ? "Clear all" : "Select all"; } }
        public void All() { if (Warns) return; bool on = Picked == 0; foreach (var a in Live) a.Selected = on; }

        public void Refresh() { foreach (var name in new[] { "Any", "Count", "Summary", "Spoken", "CanAll", "AllLabel" }) Changed(name); }
    }

    /// <summary>An app in a plain list: recently updated, history or skipped.</summary>
    public class Line : Notifier {
        public string Id { get; set; }
        public string Name { get; set; }
        public ImageSource Icon { get; set; }
        public bool HasIcon { get { return Icon != null; } }
        public string Letter { get { return string.IsNullOrEmpty(Name) ? "?" : Name.Substring(0, 1).ToUpperInvariant(); } }
        public string From { get; set; }
        public string To { get; set; }
        /// <summary>Shown instead of the versions, when there is something to say.</summary>
        public string Note { get; set; }
        public bool HasNote { get { return !string.IsNullOrEmpty(Note); } }
        public string When { get; set; }
        public string BackName { get { return "Stop skipping " + Name; } }

        public string MoreName { get { return "More for " + Name; } }
        /// <summary>The menu that leads back to the version before. Hidden keeps its place, so that the versions stay in line.</summary>
        public Visibility Menu { get; private set; }
        public void SetMenu(Visibility menu) { if (Menu == menu) return; Menu = menu; Changed("Menu"); }
    }

    /// <summary>One past run, which can be opened and closed.</summary>
    public class PastRunView : Notifier {
        readonly PastRun run; bool open;

        public PastRunView(PastRun run, Store store, bool open) {
            this.run = run; this.open = open;
            Lines = run.Apps.Select(a => new Line { Id = a.Id, Name = a.Name, From = a.From, To = a.To, Note = a.Ok ? "" : a.Note, Icon = store.Icon(a.Id) }).ToList();
        }

        public List<Line> Lines { get; private set; }
        public string When { get { return Session.Day(run.When, "d MMMM") + ", " + run.When.ToShortTimeString(); } }
        public string What {
            get {
                int ok = run.Apps.Count(a => a.Ok), n = run.Apps.Count;
                return ok == 0 ? "Nothing was updated" : ok == n ? run.Apps.All(a => a.Back) ? "Went back a version" : Session.Count(n, "app updated", "apps updated") : ok + " of " + n + " apps updated";
            }
        }
        public string Spoken { get { return When + ", " + What; } }
        public bool Open { get { return open; } set { open = value; Changed("Open"); } }
        public void Refresh() { Changed("When"); Changed("Spoken"); }

        /// <summary>Only an app's latest update can be taken back, and only to a version that is known.</summary>
        /// <param name="seen">The apps in newer runs. Takes in the ones in this run.</param>
        public void Offer(HashSet<string> seen) {
            var can = run.Apps.Select(a => a.Ok && seen.Add(a.Id) && !a.Back && Rules.Numbers(a.From) != null && WingetText.IsSafeVersion(a.From)).ToList();
            for (int i = 0; i < Lines.Count; i++) Lines[i].SetMenu(can[i] ? Visibility.Visible : can.Contains(true) ? Visibility.Hidden : Visibility.Collapsed);
        }
    }
}

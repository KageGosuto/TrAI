using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Automation;

namespace TrAI
{
    /// <summary>Reads windows through Windows' own accessibility service, the way a screen reader does.</summary>
    sealed class UiaScreen : Reader.IScreen
    {
        static readonly AutomationProperty[] Wanted = { AutomationElement.AutomationIdProperty, AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty };
        static CacheRequest Request(TreeScope scope) { var c = new CacheRequest { TreeScope = scope, TreeFilter = Automation.ControlViewCondition, AutomationElementMode = AutomationElementMode.Full }; foreach (var p in Wanted) c.Add(p); return c; }

        sealed class Node : INode
        {
            public readonly AutomationElement E; readonly bool full; IList<INode> kids;
            public Node(AutomationElement e, bool full) { E = e; this.full = full; }
            public string Id { get { return E.Cached.AutomationId; } }
            public string Name { get { return E.Cached.Name; } }
            public string Kind { get { return E.Cached.ControlType.ProgrammaticName.Replace("ControlType.", ""); } }
            public Rectangle Box { get { return Rect(E.Cached.BoundingRectangle); } }
            public INode Parent { get { var p = TreeWalker.ControlViewWalker.GetParent(E, Request(TreeScope.Element)); return p == null || p == AutomationElement.RootElement ? null : new Node(p, false); } }
            public IList<INode> Children
            {
                get
                {
                    if (kids != null) return kids;
                    if (full) return kids = E.CachedChildren.Cast<AutomationElement>().Select(c => (INode)new Node(c, true)).ToList();
                    using (Request(TreeScope.Element).Activate()) return kids = E.FindAll(TreeScope.Children, Automation.ControlViewCondition).Cast<AutomationElement>().Select(c => (INode)new Node(c, false)).ToList();
                }
            }
            public INode Whole() { return new Node(E.GetUpdatedCache(Request(TreeScope.Subtree)), true); }
        }
        static Rectangle Rect(System.Windows.Rect r) { return r.IsEmpty || double.IsInfinity(r.Width) ? Rectangle.Empty : new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height); }

        IntPtr window; INode area, box;

        public Reader.View Look(IntPtr w, bool mustBeEmptyBox)
        {
            if (w != window) { window = w; area = box = null; }
            var focus = Focused(w);
            if (focus != null && (box == null || !Automation.Compare(((Node)focus).E, ((Node)box).E))) { box = focus; area = null; }
            if (mustBeEmptyBox && (focus == null || !IsEmpty(((Node)focus).E))) return null;
            if (box == null) box = Lowest(w); if (box == null) return null;
            for (int go = 0; go < 2; go++)
            {
                if (area == null) area = Finder.Above(((Node)box).E.GetUpdatedCache(Request(TreeScope.Element)) is AutomationElement e ? new Node(e, false) : box);
                if (area == null) return null;
                try
                {
                    var all = area.Whole(); var seen = Shown(all.Box, w); if (seen.Height < 60) throw new ElementNotAvailableException();
                    return new Reader.View { Pieces = Finder.Read(all, seen), Area = seen, Place = string.Join(".", ((Node)area).E.GetRuntimeId()), Empty = mustBeEmptyBox };
                }
                catch (ElementNotAvailableException) { area = null; }       // the app built a new list, such as for another channel
            }
            return null;
        }

        /// <summary>Browsers give a scrolled list its full height, most of it outside the window. Keep the part below the window's title and toolbar.</summary>
        static Rectangle Shown(Rectangle r, IntPtr w)
        {
            Native.RECT q; if (!Native.GetWindowRect(w, out q) || r.Top >= q.T) return r;
            return Rectangle.Intersect(r, Rectangle.FromLTRB(q.L, q.T + TrAI.Look.S(80), q.R, q.B));
        }

        static INode Focused(IntPtr w)
        {
            try
            {
                AutomationElement e; using (Request(TreeScope.Element).Activate()) e = AutomationElement.FocusedElement; if (e == null || e.Current.IsPassword) return null;
                uint a, b; Native.GetWindowThreadProcessId(w, out a); b = (uint)e.Current.ProcessId; var t = e.Current.ControlType; object v;
                bool writes = t == ControlType.Edit || (e.TryGetCurrentPattern(ValuePattern.Pattern, out v) && !((ValuePattern)v).Current.IsReadOnly && t != ControlType.Document && t != ControlType.ComboBox);
                return a == b && writes ? new Node(e, false) : null;
            }
            catch (ElementNotAvailableException) { return null; }
        }

        /// <summary>Nothing has the cursor yet: a chat's text box is the lowest wide one.</summary>
        static INode Lowest(IntPtr w)
        {
            using (Request(TreeScope.Element).Activate())
            {
                var root = AutomationElement.FromHandle(w); var whole = Rect(root.Current.BoundingRectangle);
                return root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)).Cast<AutomationElement>().Select(e => (INode)new Node(e, false))
                    .Where(n => n.Box.Width > whole.Width / 5 && n.Box.Top > whole.Top + whole.Height / 2).OrderByDescending(n => n.Box.Top).FirstOrDefault();
            }
        }

        static bool IsEmpty(AutomationElement e)
        {
            object v; if (e.TryGetCurrentPattern(TextPattern.Pattern, out v)) return ((TextPattern)v).DocumentRange.GetText(20).Trim('\uFFFC', '\uFEFF', '\u200B', ' ', '\r', '\n') == "";
            return e.TryGetCurrentPattern(ValuePattern.Pattern, out v) && ((ValuePattern)v).Current.Value.Trim() == "";
        }
    }
}

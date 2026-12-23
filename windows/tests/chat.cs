using System; using System.IO; using System.Windows.Forms; using System.Drawing;
// Stand-in chat app for end-to-end tests: Enter sends, Shift+Enter is a new line.
class Chat : Form { static string log = "C:\\chat.log"; TextBox t = new TextBox { Multiline = true, Dock = DockStyle.Bottom, Height = 60, Font = new Font("Arial", 14) }; ListBox l = new ListBox { Dock = DockStyle.Fill, Font = new Font("Arial", 14) }; TextBox pw = new TextBox { Dock = DockStyle.Top, UseSystemPasswordChar = true };
 Chat() { Text = "Chat"; StartPosition = FormStartPosition.Manual; Location = new Point(60, 60); Size = new Size(700, 420); Controls.Add(l); Controls.Add(t); Controls.Add(pw); Shown += (o, e) => t.Focus();
  t.KeyDown += (o, e) => { if (e.KeyCode == Keys.A && e.Control) t.SelectAll(); if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; File.AppendAllText(log, "SENT " + t.Text.Replace("\r\n", "\\n") + "\n"); l.Items.Add(t.Text); t.Clear(); } };
  t.TextChanged += (o, e) => File.WriteAllText("C:\\box.txt", t.Text); pw.TextChanged += (o, e) => File.WriteAllText("C:\\pw.txt", pw.Text); }
 [STAThread] static void Main() { Application.Run(new Chat()); } }

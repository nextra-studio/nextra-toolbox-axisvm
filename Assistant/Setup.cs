using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Nextra.Assistant
{
    /// <summary>
    /// "setup": gives nextra.axisvm and nextra.rhinogh the toolbox scripts, the workflow and the skill, in their folders for
    /// the user's own files (which their updates leave alone). Only where those programs are; never over a file of the user.
    /// The skill in nextra.rhinogh is the user's choice: its switch (Settings > Skills) or the button in AxisVM adds it, the
    /// installer only keeps one that is there up to date. nextra.axisvm reads the skill from this program's folder while its
    /// switch is on (toolbox.txt); the button switches it on too.
    /// </summary>
    public static class Setup
    {
        private const string Marker = "installed by Nextra Toolbox for AxisVM", SkillName = "nextra-axisvm-toolbox";

        private sealed class Item { public string From, To; }

        /// <param name="source">The folder of the program: scripts, workflows and skill are beside it.</param>
        /// <param name="roaming">%APPDATA%.</param>
        public static string Run(string source, string roaming, string backups, bool remove, bool dry, bool skill)
        {
            StringBuilder b = new StringBuilder(); bool any = false;
            foreach (string program in new[] { "NextraAxisVM", "NextraRhinoGh" })
            {
                string user = Path.Combine(roaming, program, "user"), name = program == "NextraAxisVM" ? "nextra.axisvm" : "nextra.rhinogh";
                if (!Directory.Exists(user)) { b.AppendLine(name + ": not on this computer, nothing to do."); continue; }
                any = true; int put = 0, same = 0, gone = 0; List<string> kept = new List<string>();
                string mine = Path.Combine(user, "skills", SkillName); bool rhino = program == "NextraRhinoGh";
                foreach (Item i in Items(source, user, rhino, rhino && (skill || Directory.Exists(mine))))
                {
                    bool there = File.Exists(i.To);
                    if (there && !Ours(i.To, user)) { kept.Add(i.To); continue; }
                    if (remove) { if (there) { gone++; if (!dry) { Keep(i.To, roaming, backups); File.Delete(i.To); } } continue; }
                    byte[] text = File.ReadAllBytes(i.From);
                    if (there && File.ReadAllBytes(i.To).SequenceEqual(text)) { same++; continue; }
                    put++; if (dry) continue;
                    if (there) Keep(i.To, roaming, backups);
                    Directory.CreateDirectory(Path.GetDirectoryName(i.To)); File.WriteAllBytes(i.To, text);
                }
                if (remove && !dry && rhino && Directory.Exists(mine) && !File.Exists(Path.Combine(mine, "SKILL.md")))
                {
                    foreach (string note in new[] { ".source", ".sha" }) File.Delete(Path.Combine(mine, note));   // written by the switch
                    foreach (string d in Directory.GetDirectories(mine, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Concat(new[] { mine })) if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
                }
                string flag = Path.Combine(roaming, program, "toolbox.txt");
                if (!rhino && !dry && remove) File.Delete(flag); else if (!rhino && !dry && skill) File.WriteAllText(flag, "on");
                b.AppendLine(name + ": " + (remove ? gone + (dry ? " files would be removed." : " files removed.") : put + (dry ? " files would be written, " : " files written, ") + same + " were up to date."));
                foreach (string k in kept) b.AppendLine("  Left alone, because it is not the toolbox's: " + k);
            }
            if (any && !remove && !dry) b.AppendLine("Start the assistant again, so it sees them.");
            return b.ToString().TrimEnd();
        }

        private static IEnumerable<Item> Items(string source, string user, bool rhino, bool withSkill)
        {
            foreach (string f in Files(Path.Combine(source, "scripts")).Where(f => rhino || Path.GetFileName(f) != "axisvm_rhino.py")) yield return new Item { From = f, To = Path.Combine(user, "scripts", Path.GetFileName(f)) };
            foreach (string f in Files(Path.Combine(source, "workflows"))) yield return new Item { From = f, To = Path.Combine(user, "workflows", Path.GetFileName(f)) };
            string skill = Path.Combine(source, "skill", SkillName);
            if (withSkill) foreach (string f in Files(skill).OrderBy(f => Path.GetFileName(f) == "SKILL.md" ? 1 : 0)) yield return new Item { From = f, To = Path.Combine(user, "skills", SkillName, f.Substring(skill.Length + 1)) };
        }

        private static string[] Files(string folder)
        {
            if (!Directory.Exists(folder)) throw new Problem("The installation is not complete: " + folder + " is missing. Run the toolbox installer again.");
            return Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
        }

        /// <summary>A script or workflow says so itself; the files of the skill go by its SKILL.md.</summary>
        private static bool Ours(string file, string user)
        {
            string skill = Path.Combine(user, "skills", SkillName);
            if (!file.StartsWith(skill + "\\", StringComparison.OrdinalIgnoreCase)) return File.ReadAllText(file).Contains(Marker);
            string head = Path.Combine(skill, "SKILL.md");
            return File.Exists(head) && File.ReadAllText(head).Contains(Marker);
        }

        private static readonly string Stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        private static void Keep(string file, string roaming, string backups)
        {
            string to = Path.Combine(backups, Stamp, "assistant", file.Substring(roaming.TrimEnd('\\').Length + 1));
            Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(file, to, true);
        }
    }
}

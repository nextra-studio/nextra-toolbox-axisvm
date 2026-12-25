using System.Collections.Generic;
using System.Linq;
using AxisVM_plugin.Functions;

namespace Nextra.Assistant.Tools
{
    public sealed class EndPins : Tool
    {
        public EndPins()
        {
            Name = "end_pins"; Group = "3. Change the model"; Writes = true; Line = "Give beams and ribs hinges or rotational springs at their ends; lines in one direction count as one beam, so only its real ends are released.";
            Words = "hinge pin release releases moment semi rigid semi-rigid spring connection rotation stiffness end ends simply supported";
            Args = new[]
            {
                Arg.Ids("lines", "lines"), Arg.Choice("at", "Which ends of each chain of lines.", "both", "start", "end").Or("both"), new Arg("stiffness_kNm_rad", Kind.Number, "Rotational spring. 0: a full hinge.").Or("1").Between(0, 1e9),
                Arg.Choice("about", "Which bending is released. y: only about local y, the strong axis of an upright section (vertical load, \"hinged about the horizontal axis\"). z: only about local z.", "both", "y", "z").Or("both"), new Arg("torsion", Kind.Flag, "Release torsion as well, at one end only so that the beam cannot spin.").Or("false"), new Arg("keep_others", Kind.Flag, "true: leave releases elsewhere in these lines. false: make them rigid first.").Or("false"),
                new Arg("turn_lines", Kind.Flag, "Let all lines of a chain point the same way.").Or("true"), new Arg("continue_into_unselected", Kind.Flag, "true: an end that goes on straight into a line that was not given is no end.").Or("false"),
                new Arg("angle_deg", Kind.Number, "Lines that bend less than this are one beam.").Or("15").Between(0, 90), Arg.DryRun()
            };
            Examples = new[] { new Example("Full hinges at both ends of beams 1 to 4", "{\"lines\": \"1-4\", \"stiffness_kNm_rad\": 0}"), new Example("Which ends would be released", "{\"lines\": \"selected\", \"dry_run\": true}") };
            Notes = new[] { "The default is a small spring of 1 kNm/rad, which behaves as a hinge and keeps the analysis stable." };
        }

        public override void Run(Call c)
        {
            List<int> ids = c.Ids("lines"); double k = c.Num("stiffness_kNm_rad"); string at = c.Str("at");
            EndPinSettings s = new EndPinSettings
            {
                Target = at == "start" ? PinTarget.ChainStartNode : at == "end" ? PinTarget.ChainEndNode : PinTarget.ChainBothEnds, Axes = c.Str("about") == "y" ? PinAxes.LocalY : c.Str("about") == "z" ? PinAxes.LocalZ : PinAxes.Both, IsSemiRigid = k > 0, Stiffness = k > 0 ? k : 1, ReleaseTorsion = c.Flag("torsion"),
                ModifyIntermediateReleases = !c.Flag("keep_others"), AutoOrient = c.Flag("turn_lines"), CheckModelContinuity = c.Flag("continue_into_unselected"), AngleTolerance = c.Num("angle_deg")
            };
            string how = k > 0 ? "a spring of " + Call.F(k) + " kNm/rad" : "a full hinge"; if (c.Str("about") != "both") how += " about local " + c.Str("about") + " only";
            if (c.Flag("dry_run"))
            {
                EndPinAssignFunction.ChainPlan p = EndPinAssignFunction.Plan(c.Model, ids, s, false); List<EndPinAssignFunction.PinEnd> ends = EndPinAssignFunction.Targets(p, s);
                c.Say("Would give " + Call.Count(ends.Count, "end", "ends") + " of " + Call.Count(p.Chains, "beam", "beams") + " " + how + ". Nothing was changed."); Ends(c, ends); c.Notes(p.Warnings); Joined(c, p, s); return;
            }
            Joined(c, EndPinAssignFunction.Plan(c.Model, ids, s, false), s);
            EndPinAssignFunction.EndPinResult r = EndPinAssignFunction.Run(c.Model, ids, s);
            c.Say("Gave " + Call.Count(r.Pinned, "end", "ends") + " of " + Call.Count(r.Chains, "beam", "beams") + " " + how + ". Made rigid first: " + r.Reset + ". Lines turned: " + r.Turned + "."); Ends(c, r.Ends); c.Notes(r.Warnings);
        }
        /// <summary>Members of their own that lie in one line (two beams with a column between them) count as one beam: said, since the ends between them stay as they are.</summary>
        private static void Joined(Call c, EndPinAssignFunction.ChainPlan p, EndPinSettings s)
        {
            foreach (var chain in p.LineIds.GroupBy(i => p.ChainOf[i]))
            {
                var members = chain.GroupBy(i => c.Model.Lines.Item[i].MemberID).Where(g => g.Key > 0).ToList(); if (members.Count < 2) continue;
                c.Notes(new[] { "Members " + string.Join(" and ", members.Select(g => g.Key + " (lines " + Find.Ranges(g.ToList()) + ")")) + " lie in one line and count as ONE beam: no new hinge between them. If they are separate beams, for example with a column between them, call end_pins once for the lines of each." });
            }
        }
        private static void Ends(Call c, List<EndPinAssignFunction.PinEnd> ends) { c.Table(new[] { "line", "end", "node" }, ends.Select(e => new[] { e.LineId.ToString(), e.AtStart ? "start" : "end", e.At.NodeId.ToString() }), 30, "not shown"); }
    }
}

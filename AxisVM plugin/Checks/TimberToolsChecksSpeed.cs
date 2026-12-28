using System;
using System.Collections.Generic;
using System.Linq;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVM_plugin.Functions;
using AxisVM_plugin.UI;
using Nextra.Results;

internal static partial class TimberToolsChecks
{
    /// <summary>What every tool reads when it opens, on a large model: the file named in NEXTRA_SPEED_MODEL, best a copy. Only "Send to Rhino" changes the open model (it marks what it sent); nothing is saved.</summary>
    private static void BigRead()
    {
        string file = Environment.GetEnvironmentVariable("NEXTRA_SPEED_MODEL"); if (string.IsNullOrEmpty(file)) { Console.WriteLine("      NEXTRA_SPEED_MODEL is not set: nothing to do"); return; }
        if (updating) { m.EndUpdate(); updating = false; } Check(m.LoadFromFile(file) == Yes, "opened"); double limit = 15; string part = Environment.GetEnvironmentVariable("NEXTRA_SPEED_ONLY") ?? ""; Action<string, Func<object>> time = (what, run) => { if (part.Length > 0 && !part.Split('|').Any(x => what.IndexOf(x) >= 0) && what != "lines and nodes in bulk") return; System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); object o = null; string bad = null; try { o = run(); } catch (Exception ex) { bad = ex.GetType().Name + ": " + ex.Message; } double s = w.Elapsed.TotalSeconds; Check(bad == null && s < limit, s.ToString("0.00") + " s  " + what + ": " + (bad ?? "" + o)); };
        ModelTable t = null; time("lines and nodes in bulk", () => (t = new ModelTable(m)).Lines + " lines"); List<int> built = Enumerable.Range(1, t.Lines).Where(t.IsBuilt).ToList(); int joint = Enumerable.Range(1, t.Nodes).First(n => t.LinesAt(n).Count(t.IsMember) > 1);
        time("direction of local x, bulk and one by one", () =>
        {
            Array got; m.Lines.BulkGetAttr_V161(Enumerable.Range(1, t.Lines).ToArray(), out got); RLineAttr_V161[] a = ModelTable.Copy<RLineAttr_V161>(got); int members = 0, plain = 0, plainDrawn = 0, plainAll = 0, kdef = 0, all = 0;
            foreach (int l in built.Where((x, k) => k % (built.Count / 500 + 1) == 0)) { IAxisVMLine x = m.Lines.Item[l]; bool turned = a[l - 1].LocalXOrientation == EMemberLocXOrientation.mlxo_ji; int i = Math.Min(t.A[l], t.B[l]), j = Math.Max(t.A[l], t.B[l]); all++; if (x.StartNode == (turned ? j : i) && x.EndNode == (turned ? i : j)) members++; if (Math.Abs(x.Timber_kdef - t.Kdef[l]) < 1e-5) kdef++; }
            for (int l = 1; l <= t.Lines; l += t.Lines / 300 + 1) if (!t.IsBuilt(l)) { plainAll++; IAxisVMLine x = m.Lines.Item[l]; if (x.StartNode == Math.Min(t.A[l], t.B[l])) plain++; if (x.StartNode == t.A[l]) plainDrawn++; }
            if (members < all) throw new Exception(members + " of " + all); return members + " of " + all + " beams the same, kdef " + kdef + "; of " + plainAll + " plain lines " + plain + " from the lower node, " + plainDrawn + " as drawn; references " + string.Join(", ", built.GroupBy(l => a[l - 1].Reference).Select(g => { RReference r = new RReference(); if (g.Key > 0) m.References.GetItem(g.Key, ref r); return g.Count() + " x " + (g.Key == 0 ? "none" : r.ReferenceType.ToString()); }));
        });
        time("items without a mark", () => { Array ids; return "answer " + m.Lines.Attachments.GetIndexesByName("NextraNothing", out ids) + ", list " + (ids == null ? "none" : ids.Length.ToString()); });
        time("counts", () => m.Nodes.Count + " nodes, " + built.Count + " members, " + m.Domains.Count + " domains, " + m.LoadPanels.Count + " load panels, " + m.Surfaces.Count + " surfaces");
        time("load panels", () =>
        {
            Dictionary<string, int> kinds = new Dictionary<string, int>();
            for (int i = 1, n = m.LoadPanels.Count; i <= n; i++)
            {
                string k; try { IAxisVMLoadPanel p = m.LoadPanels.Item[i]; Array ids = null; int rim = p.GetContourLineIDs(ref ids); AxisVMLines3d poly; int c = p.GetContourPolygon(out poly); double low = 1e9, high = -1e9; for (int j = 1; poly != null && j <= poly.Count; j++) { RLine3d s = new RLine3d(); poly.GetItem(j, ref s); low = Math.Min(low, s.P1.z); high = Math.Max(high, s.P1.z); } k = (rim > 0 ? "contour lines" : "no contour lines " + rim) + ", polygon " + (c >= 3) + ", " + (high < low ? "no height" : high - low < 0.05 ? "level" : "standing"); } catch (Exception ex) { k = ex.GetType().Name + " " + ex.Message; }
                int had; kinds.TryGetValue(k, out had); kinds[k] = had + 1;
            }
            return string.Join("; ", kinds.Select(k => k.Value + " x " + k.Key));
        });
        time("one call per line, 200 of them", () => { for (int i = 1; i <= 200; i++) { ELineType x = m.Lines.Item[i].LineType; } return ""; }); time("marks of Rhino, 200 lines", () => { for (int i = 1; i <= 200; i++) LinkState.Read(m.Lines.Attachments, LinkState.Guid, i); return ""; }); time("marks of Rhino, all lines, in the cache", () => { LinkState.BeginCache(m); try { int n = 0; AxisVMAttachments a = m.Lines.Attachments; for (int i = 1; i <= t.Lines; i++) if (LinkState.Read(a, LinkState.Guid, i) != null) n++; return n; } finally { LinkState.EndCache(); } });
        time("picture of 20 members in the model", () => ModelScene.Lines(m, built.Take(20), Nextra.Ui.Scene3.Blue).Bars.Count + " bars"); time("picture of the whole model", () => { Nextra.Ui.Scene3 s = ModelScene.Whole(m); return s == null ? "too large" : s.Bars.Count + " bars, " + s.Plates.Count + " plates"; });
        FloorModel f = null; time("Floor vibration", () => { f = FloorVibrationFunction.Read(m); return f.Levels.Count + " floors, " + f.Faces.Count + " elements, " + f.Panels.Count + " load panels"; }); time("its window", () => { using (FloorVibrationForm w = new FloorVibrationForm(f)) return w.Problem; });
        time("Connection check, one joint", () => ConnectionCheckFunction.Read(m_app, m, new List<int>(), new HashSet<int> { joint }).Joints.Count + " joint");
        LiveResults live = null; time("Results, kinds", () => { live = new LiveResults(m); return live.Kinds.Count; }); time("Results, model", () => live.Model.Count + " elements");
        time("local z of the results, against AxisVM", () =>
        {
            int same = 0, all = 0; List<ResultElement> bars = live.Model.Where(e => e.What == "line" && e.LocalZ != null).ToList();
            for (int k = 0; k < bars.Count; k += bars.Count / 300 + 1)
            {
                ResultElement e = bars[k]; RMatrix3x3 x = new RMatrix3x3(); m.Members.Item[t.Member[e.Id]].GetTrMatrix(ref x); double[] z = e.LocalZ; all++;
                Func<double, double, double, bool> eq = (p, q, r) => Math.Abs(p - z[0]) + Math.Abs(q - z[1]) + Math.Abs(r - z[2]) < 1e-3; if (eq(x.e31, x.e32, x.e33) || eq(x.e13, x.e23, x.e33)) same++;
            }
            if (same < all) throw new Exception(same + " of " + all); return same + " of " + all + " the same";
        });
        time("Results, properties", () => live.Properties.Count);
        TimberSlsBackend b = new TimberSlsBackend(m_app, m); TimberSlsSettings st = new TimberSlsSettings(); st.FloorLines.AddRange(Enumerable.Range(1, t.Lines).Where(t.IsMember)); time("Timber SLS, beams of all members", () => b.Preview(st, new List<string>()).Count + " beams");
        time("marks, 100 each", () =>
        {
            AxisVMAttachments a = m.Lines.Attachments; Func<Action<int>, string> each = run => { System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 1; i <= 100; i++) run(i); return (w.Elapsed.TotalMilliseconds / 100).ToString("0.00") + " ms"; };
            byte[] text = Enumerable.Repeat((byte)65, 80).ToArray(); Array data = Array.CreateInstance(typeof(byte), new[] { 80 }, new[] { 1 }); text.CopyTo(data, 1);
            return "delete nothing " + each(i => { try { a.Delete("NextraSpeed", i); } catch { } }) + ", add " + each(i => a.AddData("NextraSpeed", i, data)) + ", read " + each(i => LinkState.Read(a, "NextraSpeed", i)) + ", delete " + each(i => { try { a.Delete("NextraSpeed", i); } catch { } });
        });
        time("cost of one call", () =>
        {
            Func<Action<int>, string> each = run => { System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 1; i <= 100; i++) run(i); return (w.Elapsed.TotalMilliseconds / 100).ToString("0.00") + " ms"; };
            IAxisVMLines ls = m.Lines; IAxisVMLine one = ls.Item[1]; IAxisVMMembers ms = m.Members; IAxisVMLoads ld = m.Loads; IAxisVMNodalSupports ns = m.NodalSupports; IAxisVMDomains ds = m.Domains;
            return "model.Lines " + each(i => { object o = m.Lines; }) + ", lines.Item " + each(i => { object o = ls.Item[i]; }) + ", line.LineType " + each(i => { object o = one.LineType; }) + ", model.Members " + each(i => { object o = m.Members; }) + ", members.Item " + each(i => { object o = ms.Item[i]; }) + ", model.Loads " + each(i => { object o = m.Loads; }) + ", loads.LoadType " + each(i => { object o = ld.get_LoadType(i); }) + ", supports.Item " + each(i => { object o = ns.Item[i]; }) + ", domains.Item " + each(i => { object o = ds.Item[i]; }) + "; " + ld.Count + " loads, " + ns.Count + " nodal and " + m.LineSupports.Count + " line supports, " + m.EdgeConnections.Count + " edge hinges, " + m.LinkElements.Count + " links";
        });
        time("start of a member and of its line", () =>
        {
            IAxisVMMembers ms = m.Members; IAxisVMLines ls = m.Lines; int one = 0, same = 0; List<int> singles = built.GroupBy(l => t.Member[l]).Where(g => g.Key > 0 && g.Count() == 1).Select(g => g.First()).ToList();
            for (int k = 0; k < singles.Count; k += singles.Count / 300 + 1) { one++; if (ms.Item[t.Member[singles[k]]].StartNode == ls.Item[singles[k]].StartNode) same++; }
            if (same < one) throw new Exception(same + " of " + one); return same + " of " + one + " the same; " + singles.Count + " members of one line, " + built.Select(l => t.Member[l]).Distinct().Count() + " members";
        });
        time("start of a member of many lines", () =>
        {
            LinkState.BeginCache(m); try { LinkExtras x = LinkExtras.Read(m); IAxisVMMembers ms = m.Members; int all = 0, open = 0; List<IGrouping<int, int>> many = built.GroupBy(l => t.Member[l]).Where(g => g.Key > 0 && g.Count() > 1).ToList();
            for (int k = 0; k < many.Count; k += many.Count / 400 + 1) { int s = x.StartNode(many[k].ToList()); all++; if (s == 0) open++; else if (s != ms.Item[many[k].Key].StartNode) throw new Exception("member " + many[k].Key + " starts elsewhere"); }
            return (all - open) + " of " + all + " the same, " + open + " asked from AxisVM"; } finally { LinkState.EndCache(); }
        });
        time("Send, loads", () => LinkLoads.Read(m).NotSent.Count); time("Send, extras", () => LinkExtras.Read(m).Hinges.Count);
        time("Panel fastener, lines and nodes", () => new PanelFastenerFunction.Net(m).Lines.Count);
        List<int> some = built.Where(t.IsMember).Take(40).ToList(); time("End pins, 40 lines", () => EndPinAssignFunction.Plan(m, some, new EndPinSettings(), false).Chains);
        ConnectionLoadExtractorFunction.Scope scope = null; time("Connection loads, 6 lines", () => { scope = ConnectionLoadExtractorFunction.Prepare(m, some.Take(6).ToList(), new HashSet<int>()); return scope.Ends.Count + " ends, " + scope.Combinations.Count + " combinations"; });
        time("its values of 3 combinations", () => scope == null || scope.Combinations.Count == 0 ? "no combinations" : ConnectionLoadExtractorFunction.Extract(m, scope, Enumerable.Range(1, Math.Min(3, scope.Combinations.Count)).ToList(), false, ForceAxes.Global, new CustomAxes(0, 0)).All.Count + " rows");
        time("Joist check, reading 4 lines", () => JoistCheckFunction.Read(m_app, m, some.Take(4).ToList(), new List<Joist>()).Spans.Count + " spans");
        string export = Environment.GetEnvironmentVariable("NEXTRA_SPEED_LINK"); if (!string.IsNullOrEmpty(export)) time("Load from Rhino, look at the file", () => LinkLoader.Preview(m, export, LinkLoader.UnitsOf(export), 0.001).Build.Count + " objects to build");
        foreach (string kind in new[] { "line_forces", "displacements", "surface_forces" }) { string k = kind; time("Results, " + k + " of one case", () => live.Kinds.All(x => x.Key != k) || live.Cases.Count == 0 ? "none" : live.Table(ResultKind.Find(k), live.Cases[0]).Rows.Count + " rows"); }
        time("steps of Timber SLS", () =>
        {
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); IAxisVMDisplacements d = m.Results.Displacements; d.DisplacementSystem = EDisplacementSystem.dsGlobal; Array n, v, x; int lc = 1; while (lc < m.LoadCases.Count && d.GetAllLineDisplacementsByLoadCaseId(lc, 0, EAnalysisType.atLinearStatic, ELongBoolean.lbFalse, out n, out v, out x) <= 0) lc++;
            w.Restart(); d.GetAllLineDisplacementsByLoadCaseId(lc, 0, EAnalysisType.atLinearStatic, ELongBoolean.lbFalse, out n, out v, out x); string all = "all lines " + w.Elapsed.TotalSeconds.ToString("0.00") + " s"; int[] ask = built.Where(t.IsMember).Take(500).ToArray();
            w.Restart(); int got = 0; limit = 40; foreach (int l in ask) if (d.GetLineDisplacementsByLoadCaseId(l, lc, 0, EAnalysisType.atLinearStatic, ELongBoolean.lbFalse, out v, out x) > 0) got++; all += ", one line " + (w.Elapsed.TotalMilliseconds / ask.Length).ToString("0.00") + " ms (" + got + " of " + ask.Length + "); " + m.LoadCases.Count + " load cases, " + built.Count(t.IsMember) + " beam lines";
            TimberSlsBackend r = new TimberSlsBackend(m_app, m); w.Restart(); double last = 0; string step = "start"; List<string> said = new List<string>(); r.Progress = text => { double s = w.Elapsed.TotalSeconds; if (s - last > 0.4) said.Add((s - last).ToString("0.0") + " s " + step); last = s; step = text; }; SlsRun run = r.Run(st, r.ReadLoadCases()); said.Add((w.Elapsed.TotalSeconds - last).ToString("0.0") + " s " + step);
            return all + "\n         " + run.Spans.Count + " spans, " + run.Combinations.Count + " combinations: " + string.Join("\n         ", said);
        });
        limit = 15; TimberSlsForm sls = null; string kept = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nextra-bigread-" + Guid.NewGuid().ToString("N")); Environment.SetEnvironmentVariable("NEXTRA_TIMBERSLS_DIR", kept); System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        TimberSlsBackend own = new TimberSlsBackend(m_app, m); st.Roof = own.LoadSettings().Roof; own.SaveSettings(st);
        time("Timber SLS, opening the window", () => { sls = new TimberSlsForm(new TimberSlsBackend(m_app, m)); sls.Show(); System.Windows.Forms.Application.DoEvents(); return ""; });
        System.Windows.Forms.TabControl pages = sls == null ? null : (System.Windows.Forms.TabControl)typeof(TimberSlsForm).GetField("tabs", inside).GetValue(sls);
        if (pages != null) foreach (int i in new[] { 1, 2, 3 }) time("Timber SLS, tab " + (i + 1), () => { pages.SelectedIndex = i; System.Windows.Forms.Application.DoEvents(); return pages.TabPages[i].Text; });
        limit = 60; if (sls != null) time("Timber SLS, run of all beams with the drawing", () => { if (m.Results.get_ResultCaseCount(EAnalysisType.atLinearStatic) == 0) return "the model has no results"; typeof(TimberSlsForm).GetMethod("RunCheck", inside).Invoke(sls, null); System.Windows.Forms.Application.DoEvents(); SlsRun done = (SlsRun)typeof(TimberSlsForm).GetField("run", inside).GetValue(sls); if (done == null) throw new Exception("nothing was checked"); return done.Spans.Count + " spans"; }); limit = 15;
        if (sls != null) time("Timber SLS, back to the vibration tab and close", () => { pages.SelectedIndex = 3; System.Windows.Forms.Application.DoEvents(); pages.SelectedIndex = 4; System.Windows.Forms.Application.DoEvents(); sls.Close(); return ""; }); try { System.IO.Directory.Delete(kept, true); } catch { }
        limit = 150; time("Send to Rhino", () => { string link = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nextra-bigread-" + Guid.NewGuid().ToString("N") + ".json"); try { System.IO.File.WriteAllText(link, "{}"); SendResult r = RhinoLinkSender.Send(m, link); return new System.IO.FileInfo(link).Length / 1000000 + " MB"; } finally { try { System.IO.File.Delete(link); } catch { } } });
        limit = 15; time("outline of a load panel", () => { if (m.LoadPanels.Count == 0) return "no panels"; PanelBoundaryResolver.Result r; string err; PanelBoundaryResolver.TryResolve(m, 1, out r, out err); return err ?? "" + r.Segments.Count; });
    }

    /// <summary>Where the time goes when a model with a mesh is read.</summary>
    private static void Speed()
    {
        RSurfaceAttr at = new RSurfaceAttr { SurfaceType = ESurfaceType.stShell, Thickness = 0.2, MaterialId = m.Materials.AddFromCatalog(ENationalDesignCode.ndcEuroCode, "C30/37") }; int[] n = { m.Nodes.Add(0, 0, 0), m.Nodes.Add(6, 0, 0), m.Nodes.Add(6, 6, 0), m.Nodes.Add(0, 6, 0) }; int lc = Case("Q");
        int[] e = Enumerable.Range(0, 4).Select(i => Line(n[i], n[(i + 1) % 4])).ToArray(); int d = m.Domains.Add(Ids(e), ref at); foreach (int i in n) Support(i, 1, 1, 1, 0, 0, 0);
        RLoadDomainConstant q = new RLoadDomainConstant { LoadCaseId = lc, DomainId = d, SystemGLR = ESystem.sysGlobal, DistributionType = ESurfaceDomainDistributionType.sddtSurface, qz = -3 }; m.Loads.AddDomainConstant(ref q); Mesh(0.3);
        Action<string, Action> time = (what, run) => { System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); run(); Console.WriteLine("      " + w.Elapsed.TotalSeconds.ToString("0.00") + " s  " + what); };
        LiveResults live = null; time("save and analysis", () => live = Solve("Speed")); Console.WriteLine("      " + m.Nodes.Count + " nodes, " + m.Lines.Count + " lines, " + m.Surfaces.Count + " surfaces"); ResultTable t = null;
        time("cases", () => Console.WriteLine("      " + live.Cases.Count)); time("displacements, first", () => t = Table(live, "displacements", "Q")); Console.WriteLine("      " + t.Rows.Count + " rows"); time("displacements, again", () => Table(live, "displacements", "Q"));
        time("the model view", () => Console.WriteLine("      " + live.Model.Count)); time("properties", () => Console.WriteLine("      " + live.Properties.Count)); time("surface forces", () => Table(live, "surface_forces", "Q"));
        time("200 node reads", () => { for (int i = 1; i <= 200; i++) LinkState.NodeXyz(m, i); }); time("200 line reads", () => { for (int i = 1; i <= 200; i++) LinkState.LineNodes(m, i); }); time("200 attachments", () => { for (int i = 1; i <= 200; i++) LinkState.Read(m.Lines.Attachments, LinkState.Guid, i); });
    }
}

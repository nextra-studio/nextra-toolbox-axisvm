using System;
using System.Collections.Generic;
using System.Linq;

namespace AxisVM_plugin.Core
{
    /// <summary>How much of each load case counts as mass when a floor vibrates, in percent. EN 1995-1-1:2025, 9.3.1.2: permanent loads and partitions in full, and 10 % of the imposed load. Snow, wind and the load on roofs do not lie on the floor.</summary>
    public static class MassShare
    {
        public const string Why = "EN 1995-1-1:2025, 9.3.1.2: dead load and partitions 100 %, live load of floors 10 %. No roof load, snow or wind.";

        private static readonly string[] Roofs = { "roof", "dak", "dach", "toit", "tető", "teto", "tetto", "屋根", "cat h", "cat. h", "category h", "categorie h", "kategorie h" };

        /// <summary>Snow or wind by its name, for models that keep all variable loads in one plain group.</summary>
        private static bool Weather(SlsLoadCase c) { return System.Text.RegularExpressions.Regex.IsMatch((c.Name + " " + c.Group).ToLowerInvariant().Replace('_', ' '), @"\b(wind(?!ow|ing)|snow|sneeuw|schnee|neige|neve\b|nieve|vento\b|viento)|雪|風"); }

        /// <summary>The usual share of a load case.</summary>
        public static double Of(SlsLoadCase c) { return c.Role == LoadRole.Permanent ? 100 : c.Role == LoadRole.Variable && OnFloors(c) ? 10 : 0; }

        /// <summary>Live load of people and goods on a floor: not snow or wind, and not category H. AxisVM has no field for the category; H is the one with all ψ zero, or the name says it.</summary>
        public static bool OnFloors(SlsLoadCase c)
        {
            if (!c.Imposed || Weather(c) || c.Psi0 == 0 && c.Psi1 == 0 && c.Psi2 == 0) return false; string s = " " + (c.Name + " " + c.Group).ToLowerInvariant().Replace('_', ' ') + " "; return !Roofs.Any(r => r.StartsWith("cat") || r.StartsWith("kat") ? s.Contains(" " + r + " ") || s.Contains("(" + r + ")") : s.Contains(r));
        }

        /// <summary>The share a case gets when somebody ticks it: dead load in full, every other load 10 %.</summary>
        public static double Ticked(SlsLoadCase c) { return c.Role == LoadRole.Permanent ? 100 : 10; }

        /// <summary>What the share follows from, in words.</summary>
        public static string Kind(SlsLoadCase c) { return c.Role == LoadRole.Permanent ? "Dead load" : c.Role == LoadRole.Ignore ? "No role" : OnFloors(c) ? "Live load, floor" : c.Imposed && !Weather(c) ? "Live load, roof" : "Snow, wind, other"; }

        /// <summary>"100 % G, 10 % Q": the cases that count.</summary>
        public static string Tell(IEnumerable<SlsLoadCase> all) { string s = string.Join(", ", all.Where(c => c.Mass != 0).Select(c => c.Mass.ToString("0.##") + " % " + c.Name)); return s.Length == 0 ? "no load case" : s; }
    }
}

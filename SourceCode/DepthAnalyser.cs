using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ManufacturingPractice
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Collections.Generic;
    using System.Globalization;

    /// <summary>
    /// Universal CLS Parser and Depth of Cut Analyzer for Milling, Turning, and Drilling.
    /// Works on standard NX CAM CLS files (Cutter Location Source).
    /// </summary>
    public class ClsDepthAnalyzer
    {
        // ======================== BASIC DATA TYPES =============================

        /// <summary>Represents a GOTO point with position, tool axis, and rapid/feed info.</summary>
        class Goto
        {
            public double X, Y, Z;        // Position
            public double I, J, K;        // Tool axis (unit vector ideally)
            public bool Rapid;            // True if last motion was RAPID
        }

        /// <summary>Represents one toolpath sequence in the CLS file.</summary>
        class ToolPath
        {
            public string Name;
            public List<Goto> Points = new List<Goto>();
            public List<string> Cycles = new List<string>(); // store lines like CYCLE/FEDTO
        }

        public enum OperationType
        {
            Milling,
            Turning,
            Drilling,
            Unknown
        }

        /// <summary>Result structure per toolpath.</summary>
        public class DepthResult
        {
            public string ToolPathName;
            public OperationType Type;
            public double AxialDepth;
            public double RadialDepth;
            public double CycleDepth;
            public double AvgAngle; // between motion and tool axis
        }

        // ======================== MAIN ANALYZER =============================

        public static List<DepthResult> AnalyzeCls(string file)
        {
            var ci = CultureInfo.InvariantCulture;
            var lines = File.ReadAllLines(file);
            var toolpaths = new List<ToolPath>();
            ToolPath current = null;
            bool rapid = false;

            // ---------------- PARSE CLS FILE ----------------
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (line.StartsWith("TOOL PATH/", StringComparison.OrdinalIgnoreCase))
                {
                    if (current != null && current.Points.Count > 0)
                        toolpaths.Add(current);
                    current = new ToolPath { Name = line };
                }
                else if (line.Equals("RAPID", StringComparison.OrdinalIgnoreCase))
                {
                    rapid = true;
                }
                else if (line.StartsWith("CYCLE/", StringComparison.OrdinalIgnoreCase))
                {
                    current?.Cycles.Add(line);
                }
                else if (line.StartsWith("GOTO/", StringComparison.OrdinalIgnoreCase))
                {
                    var nums = line.Substring(5)
                        .Split(',')
                        .Select(s => s.Trim())
                        .Where(s => double.TryParse(s, NumberStyles.Float, ci, out _))
                        .Select(s => double.Parse(s, ci))
                        .ToArray();

                    if (nums.Length >= 3)
                    {
                        var g = new Goto
                        {
                            X = nums[0],
                            Y = nums[1],
                            Z = nums[2],
                            Rapid = rapid
                        };

                        // If I,J,K present — use them, else assume tool axis = Z+
                        if (nums.Length >= 6)
                        {
                            g.I = nums[3]; g.J = nums[4]; g.K = nums[5];
                        }
                        else
                        {
                            g.I = 0; g.J = 0; g.K = 1;
                        }

                        current?.Points.Add(g);
                    }
                    rapid = false;
                }
            }

            if (current != null && current.Points.Count > 0)
                toolpaths.Add(current);

            // ---------------- ANALYZE EACH TOOLPATH ----------------
            var results = new List<DepthResult>();
            foreach (var tp in toolpaths)
            {
                if (tp.Points.Count < 2)
                    continue;

                // Detect operation type
                var type = DetectOperationType(tp);

                double axialDepth = 0.0;
                double radialDepth = 0.0;
                double cycleDepth = GetCycleDepth(tp);
                double avgAngle = 0.0;

                // Compute average tool axis for this path
                var first = tp.Points.First();
                var toolAxis = Normalize(new double[] { first.I, first.J, first.K });

                // ---------------- DEPTH COMPUTATION ----------------
                if (type == OperationType.Milling)
                {
                    // Axial = projection along tool axis
                    var projections = tp.Points.Select(p =>
                        Dot(new double[] { p.X, p.Y, p.Z }, toolAxis)).ToList();
                    axialDepth = projections.Max() - projections.Min();
                }
                else if (type == OperationType.Turning)
                {
                    // Radial = change in X (radius) ; Axial = change in Z (length)
                    var xs = tp.Points.Select(p => Math.Abs(p.X)).ToList();
                    var zs = tp.Points.Select(p => p.Z).ToList();
                    radialDepth = xs.Max() - xs.Min();
                    axialDepth = zs.Max() - zs.Min();
                }
                else if (type == OperationType.Drilling)
                {
                    // Drilling depth = change in Z or from FEDTO cycle
                    var zs = tp.Points.Select(p => p.Z).ToList();
                    axialDepth = Math.Abs(zs.Max() - zs.Min());
                    if (cycleDepth > 0) axialDepth = cycleDepth;
                }

                // ---------------- ANGLE ANALYSIS ----------------
                // Compute angle between motion vector and tool axis
                double totalAngle = 0; int count = 0;
                for (int i = 1; i < tp.Points.Count; i++)
                {
                    var prev = tp.Points[i - 1];
                    var curr = tp.Points[i];
                    var move = Normalize(new double[] { curr.X - prev.X, curr.Y - prev.Y, curr.Z - prev.Z });
                    double dot = Clamp(Dot(move, toolAxis), -1, 1);
                    double angle = Math.Acos(dot) * 180.0 / Math.PI;
                    totalAngle += angle;
                    count++;
                }
                avgAngle = (count > 0) ? totalAngle / count : 0.0;

                // ---------------- STORE RESULT ----------------
                results.Add(new DepthResult
                {
                    ToolPathName = tp.Name,
                    Type = type,
                    AxialDepth = Math.Abs(axialDepth),
                    RadialDepth = Math.Abs(radialDepth),
                    CycleDepth = Math.Abs(cycleDepth),
                    AvgAngle = avgAngle
                });
            }

            return results;
        }

        // ======================== HELPER METHODS =============================

        /// <summary>Detect if this toolpath is Milling, Turning, or Drilling.</summary>
        private static OperationType DetectOperationType(ToolPath tp)
        {
            // If motion is mainly in XZ plane → likely turning
            bool littleYMotion = tp.Points.All(p => Math.Abs(p.Y - tp.Points[0].Y) < 1e-3);

            // If there’s a CYCLE/FEDTO line → drilling
            if (tp.Cycles.Any(c => c.Contains("FEDTO")))
                return OperationType.Drilling;

            if (littleYMotion)
                return OperationType.Turning;

            // Otherwise, assume milling if tool axis mostly along Z
            var avgIJK = Normalize(new double[]
            {
            tp.Points.Average(p => p.I),
            tp.Points.Average(p => p.J),
            tp.Points.Average(p => p.K)
            });
            if (Math.Abs(avgIJK[2]) > 0.7)
                return OperationType.Milling;

            return OperationType.Unknown;
        }

        /// <summary>Extract drilling depth from CYCLE/FEDTO line if present.</summary>
        private static double GetCycleDepth(ToolPath tp)
        {
            var ci = CultureInfo.InvariantCulture;
            foreach (var c in tp.Cycles)
            {
                var parts = c.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i].Trim().Equals("FEDTO", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < parts.Length
                        && double.TryParse(parts[i + 1], NumberStyles.Float, ci, out double val))
                    {
                        return Math.Abs(val);
                    }
                }
            }
            return 0.0;
        }

        /// <summary>Normalize a 3D vector.</summary>
        private static double[] Normalize(double[] v)
        {
            double len = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            return len < 1e-8 ? new double[] { 0, 0, 1 } : new double[] { v[0] / len, v[1] / len, v[2] / len };
        }

        /// <summary>Dot product of 3D vectors.</summary>
        private static double Dot(double[] a, double[] b)
            => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        /// <summary>Clamp value to range [-1,1] to prevent NaN in Acos.</summary>
        private static double Clamp(double val, double min, double max)
            => Math.Min(Math.Max(val, min), max);
    }

}

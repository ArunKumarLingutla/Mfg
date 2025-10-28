using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ManufacturingPractice
{
    using NXOpen.VectorArithmetic;
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using System.Text.RegularExpressions;


    class CLSDepthAnalyzer
    {
        static readonly Regex gotoRegex = new Regex(@"GOTO\s*/\s*(\-?\d+\.?\d*)\s*,\s*(\-?\d+\.?\d*)\s*,\s*(\-?\d+\.?\d*)\s*,\s*(\-?\d+\.?\d*)\s*,\s*(\-?\d+\.?\d*)\s*,\s*(\-?\d+\.?\d*)", RegexOptions.IgnoreCase);

        class GotoPoint
        {
            public Vector3 Position;
            public Vector3 ToolAxis;
        }

         public static void main(string[] args)
        {
            string desktopPath =Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

            string clsPath = Path.Combine(desktopPath, "RectangleCamAss.cls");
            var gotoPoints = ParseGotoPoints(clsPath);

            if (gotoPoints.Count < 2)
            {
                NXLogger.Instance.Log("Not enough GOTO points to analyze.");
                return;
            }

            Vector3 referenceToolAxis = Normalize(gotoPoints[0].ToolAxis);
            Dictionary<string, List<double>> depthByOperation = new Dictionary<string, List<double>>();

            for (int i = 1; i < gotoPoints.Count; i++)
            {
                var prev = gotoPoints[i - 1];
                var curr = gotoPoints[i];

                Vector3 moveVector = curr.Position - prev.Position;
                string operationType = InferOperationType(referenceToolAxis, moveVector);
                double depth = GetDepthOfCut(operationType, moveVector, referenceToolAxis);

                if (depth > 0.001)
                {
                    if (!depthByOperation.ContainsKey(operationType))
                        depthByOperation[operationType] = new List<double>();

                    depthByOperation[operationType].Add(depth);
                }
            }

            NXLogger.Instance.Log("\n📊 Depth of Cut Summary by Operation Type:");
            foreach (var kvp in depthByOperation)
            {
                NXLogger.Instance.Log($"\n🔧 {kvp.Key}:");
                foreach (var d in kvp.Value)
                    NXLogger.Instance.Log($"  - {d:F4} mm");
                NXLogger.Instance.Log($"  ➤ Max Depth: {kvp.Value.Max():F4} mm");
            }
        }
        public static Vector3 Normalize(Vector3 v)
        {
            float length = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
            if (length == 0) return new Vector3(0, 0, 0); // Avoid division by zero
            return new Vector3(v.x / length, v.y / length, v.z / length);
        }
        public static double Dot(Vector3 a, Vector3 b)
        {
            return a.x * b.x + a.y * b.y + a.z * b.z;
        }

        static List<GotoPoint> ParseGotoPoints(string filePath)
        {
            var points = new List<GotoPoint>();
            foreach (var line in File.ReadLines(filePath))
            {
                var match = gotoRegex.Match(line);
                if (match.Success)
                {
                    float x = float.Parse(match.Groups[1].Value);
                    float y = float.Parse(match.Groups[2].Value);
                    float z = float.Parse(match.Groups[3].Value);
                    float i = float.Parse(match.Groups[4].Value);
                    float j = float.Parse(match.Groups[5].Value);
                    float k = float.Parse(match.Groups[6].Value);

                    points.Add(new GotoPoint
                    {
                        Position = new Vector3(x, y, z),
                        ToolAxis = new Vector3(i, j, k)
                    });
                }
            }
            return points;
        }

        static string InferOperationType(Vector3 toolAxis, Vector3 moveVector)
        {
            Vector3 pathDir = Normalize(moveVector);
            Vector3 axisDir = Normalize(toolAxis);
            double dot = Math.Abs(Dot(pathDir, axisDir));

            if (dot > 0.99) return "Drilling";
            if (dot < 0.01) return "Milling";

            if (Math.Abs(moveVector.y) < 0.01 &&
                (Math.Abs(moveVector.x) > 0.01 || Math.Abs(moveVector.z) > 0.01))
                return "Turning";

            return "Unknown";
        }

        static double GetDepthOfCut(string operationType, Vector3 moveVector, Vector3 toolAxis)
        {
            switch (operationType)
            {
                case "Milling":
                case "Drilling":
                    return Math.Abs(Dot(moveVector, Normalize(toolAxis)));

                case "Turning":
                    return Math.Abs(moveVector.x); // or moveVector.Z for axial

                default:
                    return 0;
            }
        }
    }
}

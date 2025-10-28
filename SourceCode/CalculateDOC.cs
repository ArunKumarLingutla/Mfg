using NXOpen;
using NXOpen.CAM;
using System;
using System.Collections.Generic;

namespace NXOpenSetUPCSharp
{
    public class CalculateDOC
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
        public static List<NXOpen.CAM.Operation> GetOperations(NXOpen.Part workPart)
        {
            // Create an array of all operations in the CAM setup
            NXOpen.CAM.OperationCollection ops = workPart.CAMSetup.CAMOperationCollection;
            NXOpen.CAM.Operation[] opsArray = ops.ToArray();

            // Prepare a list to store machining operations
            List<NXOpen.CAM.Operation> machiningOps = new List<NXOpen.CAM.Operation>();

            // Loop through all operations
            for (int i = 0; i < opsArray.Length; i++)
            {
                NXOpen.CAM.NCGroup parentGrp = opsArray[i].GetParent(NXOpen.CAM.CAMSetup.View.ProgramOrder);

                // Find what top-level group the operation is in (one down from NC_PROGRAM)
                try
                {
                    for (int id = 0; id < 3; id++)
                    {
                        if (parentGrp.GetParent().Name != "NC_PROGRAM")
                        {
                            parentGrp = parentGrp.GetParent();
                        }
                    }
                }
                catch
                {
                    // Ignore errors while traversing parents
                }

                // If the operation is not in the "Unused Items" group
                if (parentGrp.Name != "NONE")
                {
                    // Get operation type
                    Type opType = opsArray[i].GetType();

                    // If it's not a control operation, add to list
                    if (!opType.Name.Contains("Control"))
                    {
                        machiningOps.Add(opsArray[i]);
                    }
                }
            }

            // Return the list of machining operations
            return machiningOps;
        }

        public static void GenerateCLS(NXOpen.CAM.CAMObject[] cAMObjects, Part workPart, string clsFilePath)
        {
            NXOpen.CAM.NCGroup programRoot = workPart.CAMSetup.GetRoot(CAMSetup.View.ProgramOrder);
            NXOpen.CAM.CAMObject[] objects = programRoot.GetMembers();

            //NXOpen.CAM.CAMObject[] objects1 = new NXOpen.CAM.CAMObject[1];
            //NXOpen.CAM.NCGroup nCGroup1 = (NXOpen.CAM.NCGroup)workPart.CAMSetup.CAMGroupCollection.FindObject("NC_PROGRAM");
            //objects1[0] = nCGroup1;
            //workPart.CAMSetup.OutputClsf(objects1, "CLSF_STANDARD", clsFilePath, NXOpen.CAM.CAMSetup.OutputUnits.Metric);


            workPart.CAMSetup.OutputClsf(cAMObjects, "CLSF_STANDARD", clsFilePath, NXOpen.CAM.CAMSetup.OutputUnits.Metric);

        }

        public static double ParseCLS(string filePath)
        {
            string opType;
            double I = 0, J = 0, K = 1;
            double X, Y, Z;
            double depthOfCut = 0.0;

            List<double[]> gotoPoints = new List<double[]>();

            string[] lines = System.IO.File.ReadAllLines(filePath);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.StartsWith("TLDATA"))
                {
                    string[] parts = line.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                    {
                        opType = parts[1].Split(',')[0];
                    }
                    continue;
                }
                else if (line.StartsWith("RAPID"))
                {
                    continue;
                }
                else if (line.StartsWith("GOTO"))
                {
                    string[] parts = line.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                    string[] coords = parts[1].Split(',');

                    if (lines[i-1].StartsWith("RAPID"))
                    {
                        if (coords.Length == 6)
                        {
                            I = Convert.ToDouble(coords[3]);
                            J = Convert.ToDouble(coords[4]);
                            K = Convert.ToDouble(coords[5]);
                        }
                        continue;
                    }
                    else
                    {
                        if (coords.Length == 6)
                        {
                            I = Convert.ToDouble(coords[3]);
                            J = Convert.ToDouble(coords[4]);
                            K = Convert.ToDouble(coords[5]);
                        }
                        X = Convert.ToDouble(coords[0]);
                        Y = Convert.ToDouble(coords[1]);
                        Z = Convert.ToDouble(coords[2]);

                        gotoPoints.Add(new double[] { X, Y, Z });
                    }
                    continue;
                }
                else if (line.StartsWith("FEDRAT"))
                {
                    if (lines[i - 2].StartsWith("GOTO"))
                    {
                        string[] parts = lines[i - 2].Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                        string[] coords = parts[1].Split(',');

                        if (coords.Length == 6)
                        {
                            I = Convert.ToDouble(coords[3]);
                            J = Convert.ToDouble(coords[4]);
                            K = Convert.ToDouble(coords[5]);
                        }
                        X = Convert.ToDouble(coords[0]);
                        Y = Convert.ToDouble(coords[1]);
                        Z = Convert.ToDouble(coords[2]);

                        gotoPoints.Add(new double[] { X, Y, Z });

                    }
                }
            }

            if (gotoPoints.Count >= 2)
            {
                Vector3d toolAxis = new Vector3d(I, J, K);
                Point3d prev = new Point3d(gotoPoints[1][0], gotoPoints[1][1], gotoPoints[1][2]);
                Point3d next = new Point3d(gotoPoints[2][0], gotoPoints[2][1], gotoPoints[2][2]);

                bool perpendicular = IsPerpendicular_VectorBetweenPoints(toolAxis, prev, next, toleranceDegrees: 1.0);
                if (perpendicular)
                {
                    if (I==1)
                    {
                        List<double> xComponent = new List<double>();
                        for (int idx = 0; idx < gotoPoints.Count; idx++)
                        {
                            xComponent.Add(Math.Abs(gotoPoints[idx][0]));
                        }
                    }
                    else if (J==1)
                    {
                        List<double> yComponent = new List<double>();
                        for (int idx = 0; idx < gotoPoints.Count; idx++)
                        {
                            yComponent.Add(Math.Abs(gotoPoints[idx][1]));
                        }
                        
                    }
                    else if (K==1)
                    {
                        List<double> zComponent = new List<double>();

                        for (int idx = 0; idx < gotoPoints.Count; idx++)
                        {
                            zComponent.Add(Math.Abs(gotoPoints[idx][2]));
                        }
                        zComponent.Sort();
                        depthOfCut = Math.Abs(zComponent[zComponent.Count - 1]) - Math.Abs(zComponent[0]);
                    }

                }
            }
            return depthOfCut;
        }
        // Returns true if toolAxis (I,J,K) and path direction (Pnext - Pprev) are perpendicular within given toleranceDegrees.
        public static bool IsPerpendicular_VectorBetweenPoints(Vector3d toolAxis, Point3d pPrev, Point3d pNext, double toleranceDegrees = 1.0)
        {
            // Compute path vector
            Vector3d v = new Vector3d(pNext.X - pPrev.X, pNext.Y - pPrev.Y, pNext.Z - pPrev.Z);

            return IsPerpendicular(toolAxis, v, toleranceDegrees);
        }

        // If you have only adjacent points p1->p2, call with those (but consider central diff if possible)
        public static bool IsPerpendicular_VectorFromPoints(Vector3d toolAxis, Point3d p1, Point3d p2, double toleranceDegrees = 1.0)
        {
            Vector3d v = new Vector3d(p2.X - p1.X, p2.Y - p1.Y, p2.Z - p1.Z);
            return IsPerpendicular(toolAxis, v, toleranceDegrees);
        }

        // For arcs: tangent = axis x (point - center)
        public static bool IsPerpendicular_Arc(Vector3d toolAxis, Point3d arcCenter, Vector3d arcAxis, Point3d pointOnArc, double toleranceDegrees = 1.0)
        {
            Vector3d r = new Vector3d(pointOnArc.X - arcCenter.X, pointOnArc.Y - arcCenter.Y, pointOnArc.Z - arcCenter.Z);
            Vector3d tangent = CrossProduct(arcAxis, r);
            return IsPerpendicular(toolAxis, tangent, toleranceDegrees);
        }

        // Core check using vectors (any Vector3d)
        public static bool IsPerpendicular(Vector3d a, Vector3d v, double toleranceDegrees = 1.0)
        {
            double magA = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
            double magV = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);

            if (magA <= 1e-12 || magV <= 1e-12)
            {
                // Degenerate vector(s) — treat as not perpendicular or handle upstream
                return false;
            }

            double dot = a.X * v.X + a.Y * v.Y + a.Z * v.Z;
            double cosTheta = dot / (magA * magV); // in range [-1,1] (floating noise possible)

            // clamp
            if (cosTheta > 1.0) cosTheta = 1.0;
            if (cosTheta < -1.0) cosTheta = -1.0;

            // angular difference from 90 deg:
            double angleDeg = Math.Acos(Math.Abs(cosTheta)) * (180.0 / Math.PI);
            // angleDeg is angle between vectors (0..90). For perpendicular we want it ~90, so here we use:
            double deviationFrom90 = Math.Abs(90.0 - angleDeg);

            return deviationFrom90 <= toleranceDegrees;
        }

        // Cross product
        public static Vector3d CrossProduct(Vector3d u, Vector3d v)
        {
            return new Vector3d(
                u.Y * v.Z - u.Z * v.Y,
                u.Z * v.X - u.X * v.Z,
                u.X * v.Y - u.Y * v.X
            );
        }
    }
}

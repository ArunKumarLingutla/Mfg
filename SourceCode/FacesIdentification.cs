using NXOpen;
using NXOpen.CAE.Connections;
using NXOpen.CAM;
using NXOpen.UF;
using NXOpen.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ManufacturingPractice
{
    public class FacesIdentification
    {
        public static List<Body> GetBodiesFromAssembly()
        {
            //This will collect all the solid bodies from the display doesn't matter wether it is in assembly or part

            UFSession theUFSession = UFSession.GetUFSession();
            Part displayPart = Session.GetSession().Parts.Display;

            List<Body> bodies = new List<Body>();

            Tag body = Tag.Null;

            theUFSession.Obj.CycleObjsInPart(displayPart.Tag, UFConstants.UF_solid_type, ref body);
            while (body != Tag.Null)
            {
                NXObject nXObject = (NXObject)NXObjectManager.Get(body);
                if (nXObject is Body)
                {
                    int bodyType;
                    theUFSession.Modl.AskBodyType(body, out bodyType);
                    if (bodyType is UFConstants.UF_MODL_SOLID_BODY)
                    {
                        Body bdy = (Body)NXObjectManager.Get(body);
                        if (bdy != null)
                        {
                            bodies.Add(bdy);
                        }
                    }
                }
                theUFSession.Obj.CycleObjsInPart(displayPart.Tag, UFConstants.UF_solid_type, ref body);
            }
            //NXLogger.Instance.Log($"no of bodies: {bodies.Count}");
            //NXLogger.Instance.Log($"no of faces: {faces.Count}");

            return bodies;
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

        public static List<double[]> ParseCLS(string filePath,out List<double> toolDir)
        {
            string opType;
            double I = 0, J = 0, K = 1;
            double X, Y, Z;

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

                    if (lines[i - 1].StartsWith("RAPID"))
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

            
            toolDir = new List<double> { I, J, K };
            return gotoPoints;
        }
        // Returns true if toolAxis (I,J,K) and path direction (Pnext - Pprev) are perpendicular within given toleranceDegrees.
        public static bool IsPerpendicular_VectorBetweenPoints(Vector3d toolAxis, Point3d pPrev, Point3d pNext, double toleranceDegrees = 1.0)
        {
            // Compute path vector
            Vector3d v = new Vector3d(pNext.X - pPrev.X, pNext.Y - pPrev.Y, pNext.Z - pPrev.Z);

            return IsPerpendicular(toolAxis, v, toleranceDegrees);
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
        // Helper: parallel
        public static bool IsParallel(Vector3d a, Vector3d v, double toleranceDegrees = 1.0)
        {
            double magA = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
            double magV = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
            if (magA <= 1e-12 || magV <= 1e-12) return false;

            double dot = a.X * v.X + a.Y * v.Y + a.Z * v.Z;
            double cosTheta = dot / (magA * magV);
            cosTheta = Math.Max(-1.0, Math.Min(1.0, cosTheta));

            double angleDeg = Math.Acos(Math.Abs(cosTheta)) * (180.0 / Math.PI);
            return angleDeg <= toleranceDegrees;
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

        //public static void GetHitListFromPointAndBodies(double[] inputPoint, List<Body> inputBodies, out int noOfHits,out IntPtr hitList )
        //{

        //}

        public static void CalculateDoc(List<double[]> gotoPoints, List<double> toolDir, Body part, Body blank)
        {
            Session theSession = Session.GetSession();
            UFSession ufs = UFSession.GetUFSession();
            if (gotoPoints.Count >= 2)
            {
                Vector3d toolAxis = new Vector3d(toolDir[0], toolDir[1], toolDir[2]);
                Point3d prev = new Point3d(gotoPoints[1][0], gotoPoints[1][1], gotoPoints[1][2]);
                Point3d next = new Point3d(gotoPoints[2][0], gotoPoints[2][1], gotoPoints[2][2]);

                bool perpendicular = IsPerpendicular_VectorBetweenPoints(toolAxis, prev, next, toleranceDegrees: 1.0);
                if (perpendicular)
                {
                    double[] origin = gotoPoints[gotoPoints.Capacity / 2];
                    double[] direction1 = new double[] { toolDir[0], toolDir[1], toolDir[2] };
                    double[] direction2 = new double[] { -toolDir[0], -toolDir[1], -toolDir[2] };
                    int numBodies = 2;
                    Tag[] bodies= new Tag[] { part.Tag, blank.Tag };
                    double[] transform = new double[16];
                    ufs.Mtx4.Identity(transform);

                    // === Step 4: Desired number of hits ===
                    int numDesired = 0; // 0 = all hit points

                    // === Step 5: Prepare outputs ===
                    NXOpen.UF.UFModl.RayHitPointInfo[] hitList1;
                    //NXOpen.UF.UFModl.RayHitPointInfo[] hitList2;
                    int numHitResults = 0;
                    RayHits(numBodies,bodies,origin,direction1,transform,out numHitResults,out hitList1, numDesired);
                    //RayHits(numBodies,bodies,origin,direction2,transform,out numHitResults,out hitList2);

                    //Point point2 = theSession.Parts.Work.Points.CreatePoint(new Point3d(hitList1[1].hit_point[0], hitList2[1].hit_point[1], hitList2[1].hit_point[2]));
                    //point2.SetVisibility(SmartObject.VisibilityOption.Visible);
                    Point point1 = theSession.Parts.Work.Points.CreatePoint(new Point3d(hitList1.FirstOrDefault().hit_point[0], hitList1.FirstOrDefault().hit_point[1], hitList1.FirstOrDefault().hit_point[2]));
                    point1.SetVisibility(SmartObject.VisibilityOption.Visible);
                    Face face1 =(Face)NXObjectManager.Get(hitList1.FirstOrDefault().hit_face);
                    Face face2 =(Face)NXObjectManager.Get(hitList1[1].hit_face);

                    face1.Color = 5; // Red
                    face2.Color = 3; // Green

                    face1.Highlight();
                    //face2.Highlight();

                    NXOpen.NXObject nullNXOpen_NXObject = null;
                    NXOpen.MeasureDistanceBuilder measureDistanceBuilder1;
                    measureDistanceBuilder1 = Session.GetSession().Parts.Work.MeasureManager.CreateMeasureDistanceBuilder(nullNXOpen_NXObject);
                    measureDistanceBuilder1.Mtype = NXOpen.MeasureDistanceBuilder.MeasureType.Minimum;

                    measureDistanceBuilder1.Object1.Value = face1;
                    measureDistanceBuilder1.Object2.Value = face2;

                    double[] guess1 = new double[3] { 0.0, 0.0, 0.0 };
                    double[] guess2 = new double[3] { 0.0, 0.0, 0.0 };

                    int guess1_given = 0;
                    int guess2_given = 0;

                    // Output arrays
                    double[] pt_on_obj1 = new double[3];
                    double[] pt_on_obj2 = new double[3];
                    double min_dist;


                    // Call UF function
                    ufs.Modl.AskMinimumDist(
                        face1.Tag,
                        face2.Tag,
                        guess1_given,
                        guess1,
                        guess2_given,
                        guess2,
                        out min_dist,
                        pt_on_obj1,
                        pt_on_obj2
                    );
                    NXOpen.UI.GetUI().NXMessageBox.Show("Depth of Cut", NXOpen.NXMessageBox.DialogType.Information, $"Calculated Depth of Cut: {min_dist} units");
                }
            }
        }
        public static void RayHits(int numBodies, Tag[] bodies, double[] origin, double[] direction, double[] transform, out int numHitResults,out NXOpen.UF.UFModl.RayHitPointInfo[] hitList, int numDesired = 0)
        {
            Session theSession = Session.GetSession();
            UFSession ufs = UFSession.GetUFSession();
            ufs.Modl.TraceARay(
                        numBodies,
                        bodies,
                        origin,
                        direction,
                        transform,
                        numDesired,
                        out numHitResults,
                        out hitList
            );
        }
    }
}

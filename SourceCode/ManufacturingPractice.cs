using NXOpen;
using NXOpen.UF;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NXOpen.CAM;
using NXOpenSetUPCSharp;
using System.IO;
using NXOpen.Features;

namespace ManufacturingPractice
{
    public class ManufacturingPractice
    {
        //class members
        private static NXOpen.Session theSession = null;
        private static NXOpen.UF.UFSession theUFSession = null;
        private static NXOpen.UI theUI = null;

        public static void Main(string[] args)
        {
            try
            {
                theSession = Session.GetSession();
                theUFSession = NXOpen.UF.UFSession.GetUFSession();
                theUI = NXOpen.UI.GetUI();
                NXOpen.Part workPart = theSession.Parts.Work;
                NXOpen.Part displayPart = theSession.Parts.Display;
                ToolSetup.InitializeTool();

                theSession.CreateCamSession();
                CAMSetup setup = workPart.CAMSetup;

                //CLSDepthAnalyzer.main(args);

                NXOpen.CAM.NCGroup programRoot = setup.GetRoot(CAMSetup.View.ProgramOrder);
                NXOpen.CAM.CAMObject[] objects = programRoot.GetMembers();


                List<NXOpen.CAM.Operation> operations= CalculateDOC.GetOperations(workPart);

                foreach (NXOpen.CAM.Operation op in operations)
                {
                    string clsFilePath = System.IO.Path.Combine(ToolVariables.OutputDirectory,op.Name+".cls");
                    NXLogger.Instance.Log("Operation: " + op.Name);
                    FacesIdentification.GenerateCLS(new NXOpen.CAM.CAMObject[] { op }, workPart, clsFilePath);

                    List<Body> bodies = FacesIdentification.GetBodiesFromAssembly();
                    List<double[]> gotoPoints = FacesIdentification.ParseCLS(clsFilePath, out List<double> toolDir);
                    FacesIdentification.CalculateDoc(gotoPoints, toolDir, bodies[0], bodies[1]);
                    NXLogger.Instance.Log($"Calculated Depth of Cut for operation {op.Name}:  units");
                }
            }
            catch (Exception ex)
            {
                NXLogger.Instance.Dispose();
            }
        }

        public static int GetUnloadOption(string arg)
        {
            //return System.Convert.ToInt32(Session.LibraryUnloadOption.Explicitly);
            return System.Convert.ToInt32(Session.LibraryUnloadOption.Immediately);
            // return System.Convert.ToInt32(Session.LibraryUnloadOption.AtTermination);
        }

        //------------------------------------------------------------------------------
        // Following method cleanup any housekeeping chores that may be needed.
        // This method is automatically called by NX.
        //------------------------------------------------------------------------------
        public static void UnloadLibrary(string arg)
        {
            try
            {
                //---- Enter your code here -----
            }
            catch (Exception ex)
            {
                //---- Enter your exception handling code here -----
                theUI.NXMessageBox.Show("Main", NXMessageBox.DialogType.Error, ex.ToString());
            }
        }
        //}
    }
}

using System;
using System.Data;
using System.Linq;
using System.Text;
using CDP4Common.EngineeringModelData;
using CDP4Reporting.DataCollection;

namespace CometReports.Reports.ListAllModelsAndIterations
{
    public class MyDataSource : OptionDependentDataCollector
    {
        public override object CreateDataObject()
        {
            StringBuilder dumpText = new StringBuilder();
            dumpText.AppendLine("==== ALL ENGINEERING MODELS AND ITERATIONS ====");

            var siteDir = this.Session.RetrieveSiteDirectory();

            // List all Model setups (metadata)
            if (siteDir == null || siteDir.Model == null || !siteDir.Model.Any())
            {
                dumpText.AppendLine("No EngineeringModelSetup objects in SiteDirectory.");
            }
            else
            {
                int i = 1;
                foreach (var setup in siteDir.Model)
                {
                    dumpText.AppendLine("ModelSet #" + i + ": " + (setup.Name ?? "(null)") + " / " + (setup.ShortName ?? "(null)") + " / " + setup.Iid.ToString());

                    // Try to find the loaded EngineeringModel instance
                    var em = this.Session.Assembler.Cache
                        .Select(x => x.Value)
                        .OfType<EngineeringModel>()
                        .FirstOrDefault(x => x.EngineeringModelSetup.Iid == setup.Iid);

                    if (em == null)
                    {
                        dumpText.AppendLine("  [No loaded EngineeringModel instance found for this setup]");
                    }
                    else
                    {
                        int k = 1;
                        foreach (var iter in em.Iteration)
                        {
                            var num = iter.IterationSetup != null ? iter.IterationSetup.IterationNumber.ToString() : "(no number)";
                            var name = iter.IterationSetup != null ? iter.IterationSetup.UserFriendlyName : "(no name)";
                            dumpText.AppendLine("  Iteration #" + k + ": IterationNumber=" + num + " Name=" + name);
                            k++;
                        }
                        if (em.Iteration.Count == 0)
                            dumpText.AppendLine("  [No Iterations found in this EngineeringModel]");
                    }
                    i++;
                }
            }

            Console.WriteLine(dumpText.ToString());

            var table = new DataTable("ModelList");
            table.Columns.Add("ModelListText", typeof(string));
            var row = table.NewRow();
            row["ModelListText"] = dumpText.ToString();
            table.Rows.Add(row);

            var ds = new DataSet();
            ds.Tables.Add(table);
            return ds;
        }
    }
}

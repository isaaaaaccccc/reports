using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Text;
using CDP4Reporting.DataCollection;
using CDP4Common.EngineeringModelData;
using CDP4Common.SiteDirectoryData;

// This data collector lists all loaded data sources (EngineeringModels) in the current session
// and dumps their public field/property names (no values).
namespace CometReports.Reports.DataSourceDump
{
    public class MyDataSource : OptionDependentDataCollector
    {
        public override object CreateDataObject()
        {
            StringBuilder modelListText = new StringBuilder();

            modelListText.AppendLine("=================== DATA SOURCES FIELD DUMP ===================");
            modelListText.AppendLine("Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            modelListText.AppendLine("Session: " + this.Session.DataSourceUri);
            modelListText.AppendLine("User: " + this.Session.ActivePerson.Name);
            modelListText.AppendLine("Open Iterations: " + this.Session.OpenIterations.Count);
            modelListText.AppendLine();

            // Get all loaded EngineeringModel data sources in the current session
            IEnumerable<EngineeringModel> allDataSources = this.Session.Retrieve<EngineeringModel>();

            int dataSourceCount = 0;
            if (!allDataSources.Any())
            {
                modelListText.AppendLine("No data sources (EngineeringModels) loaded in the current session.");
            }
            else
            {
                foreach (EngineeringModel dataSource in allDataSources)
                {
                    dataSourceCount++;
                    modelListText.AppendLine("DATA SOURCE #" + dataSourceCount.ToString() + " (Name: " + dataSource.Name + ", IId: " + dataSource.Iid + ")");
                    modelListText.AppendLine(DumpAllPublicPropertyNames(dataSource, "  "));
                    modelListText.AppendLine("------------------------------------------");
                    modelListText.AppendLine();
                }
            }
            modelListText.AppendLine("============== TOTAL DATA SOURCES: " + dataSourceCount.ToString() + " ==============");

            // Print to console for debug
            Console.WriteLine(modelListText.ToString());

            // Dataset for report
            DataTable dataTable = new DataTable("ModelList");
            dataTable.Columns.Add("ModelListText", typeof(string));
            DataRow row = dataTable.NewRow();
            row["ModelListText"] = modelListText.ToString();
            dataTable.Rows.Add(row);

            DataSet dataSet = new DataSet();
            dataSet.Tables.Add(dataTable);

            return dataSet;
        }

        // Utility: Dump all public property/field names (flat list, no values)
        private string DumpAllPublicPropertyNames(object obj, string indent)
        {
            if (obj == null) return indent + "[null object]\n";
            var sb = new StringBuilder();
            var properties = obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                                .OrderBy(p => p.Name)  // Alphabetical for readability
                                .ToList();

            if (!properties.Any())
            {
                sb.AppendLine(indent + "[No public properties]");
            }
            else
            {
                foreach (var prop in properties)
                {
                    sb.AppendLine(indent + "- " + prop.Name + " (Type: " + prop.PropertyType.Name + ")");
                }
            }
            return sb.ToString();
        }
    }
}

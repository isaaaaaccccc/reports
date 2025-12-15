// Compatible implementation with a single debug variable that logs everything about iteration name/number resolution.
// What it does:
// - Creates dyn_ModelName, dyn_OptionName, dyn_IterationNumber as DATA COLUMNS.
// - Tries to resolve iteration name from Iteration.IterationSetup or by matching IterationNumber in EngineeringModelSetup.IterationSetup[].
// - If name not found but IterationNumber exists, uses "Iteration {number}".
// - Adds a single column dbg_IterationResolution that contains a multi-line textual log of all steps and values.
// - Uses conservative reflection and avoids modern C# syntax so it compiles on older compilers.

using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;

using CDP4Reporting.DataCollection;
using CDP4Reporting.Parameters;
using CDP4Reporting.Utilities;

using CDP4Common.EngineeringModelData;
using CDP4Common.Helpers;

public static class Variables
{
    public static List<NestedElement> NestedElementTree;
    public static Iteration Iteration;
    public static string OptionDisplayName = "";
    public static string OptionShortName = "";

    public static void SetVariables(Option option)
    {
        if (option == null) return;

        Iteration = (Iteration)option.Container;

        // Option display info (use only option itself)
        OptionDisplayName = GetFirstNonEmptyProperty(option, new string[] { "Name", "ShortName" });
        if (string.IsNullOrWhiteSpace(OptionDisplayName))
        {
            try { OptionDisplayName = option.ToString(); } catch { OptionDisplayName = ""; }
        }
        OptionShortName = GetFirstNonEmptyProperty(option, new string[] { "ShortName", "Name" });
        if (string.IsNullOrWhiteSpace(OptionShortName)) OptionShortName = OptionDisplayName;

        // Tree
        NestedElementTree = new NestedElementTreeGenerator().Generate(option).ToList();
    }

    // Reflection helpers (compatible)
    public static string GetFirstNonEmptyProperty(object obj, string[] names)
    {
        if (obj == null || names == null) return "";
        try
        {
            var t = obj.GetType();
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i];
                var p = t.GetProperty(n);
                if (p == null) continue;
                var v = p.GetValue(obj, null);
                var s = v != null ? v.ToString() : null;
                if (!string.IsNullOrWhiteSpace(s)) return s;
            }
        }
        catch { }
        return "";
    }

    public static object GetProperty(object obj, string name)
    {
        if (obj == null || string.IsNullOrWhiteSpace(name)) return null;
        try
        {
            var t = obj.GetType();
            var p = t.GetProperty(name);
            if (p == null) return null;
            return p.GetValue(obj, null);
        }
        catch { }
        return null;
    }

    public static long? GetLongProperty(object obj, string name)
    {
        if (obj == null || string.IsNullOrWhiteSpace(name)) return null;
        try
        {
            var t = obj.GetType();
            var p = t.GetProperty(name);
            if (p == null) return null;
            var v = p.GetValue(obj, null);
            if (v == null) return null;
            try { return Convert.ToInt64(v); } catch { return null; }
        }
        catch { }
        return null;
    }

    public static System.Collections.IEnumerable GetEnumerableProperty(object obj, string[] names)
    {
        if (obj == null || names == null) return null;
        for (int i = 0; i < names.Length; i++)
        {
            object v = GetProperty(obj, names[i]);
            if (v is System.Collections.IEnumerable) return (System.Collections.IEnumerable)v;
        }
        return null;
    }

    // Model name: setup → top element → option → "Model"
    public static string GetModelDisplayName()
    {
        object model = Iteration != null ? Iteration.Container : null;
        object setup = GetProperty(model, "EngineeringModelSetup");
        string modelName = GetFirstNonEmptyProperty(setup, new string[] { "Name", "ShortName" });
        if (!string.IsNullOrWhiteSpace(modelName)) return modelName;

        if (Iteration != null && Iteration.TopElement != null)
        {
            string te = Iteration.TopElement.ShortName;
            if (!string.IsNullOrWhiteSpace(te)) return te;
        }

        if (!string.IsNullOrWhiteSpace(OptionDisplayName)) return OptionDisplayName;
        return "Model";
    }

    // Iteration name with full debug block:
    // Steps:
    // 1) Try Iteration.IterationSetup.Name or ShortName
    // 2) Else match IterationNumber to EngineeringModelSetup.IterationSetup[] and use Name/ShortName
    // 3) Else if IterationNumber exists, use "Iteration {number}"
    // 4) Else empty
    public static string ResolveIterationNumberWithDebug(out string debug)
    {
        var sb = new StringBuilder();
        sb.AppendLine("DEBUG: Iteration Resolution");
        sb.AppendLine("-------------------------------------------");

        // Gather Iteration info
        sb.AppendLine("Iteration exists: " + (Iteration != null ? "true" : "false"));

        object iterSetup = GetProperty(Iteration, "IterationSetup");
        sb.AppendLine("Iteration.IterationSetup exists: " + (iterSetup != null ? "true" : "false"));
        string iterSetupName = GetFirstNonEmptyProperty(iterSetup, new string[] { "Name" });
        string iterSetupShortName = GetFirstNonEmptyProperty(iterSetup, new string[] { "ShortName" });
        sb.AppendLine("Iteration.IterationSetup.Name: " + (iterSetupName ?? ""));
        sb.AppendLine("Iteration.IterationSetup.ShortName: " + (iterSetupShortName ?? ""));

        if (!string.IsNullOrWhiteSpace(iterSetupName) || !string.IsNullOrWhiteSpace(iterSetupShortName))
        {
            string chosen = !string.IsNullOrWhiteSpace(iterSetupName) ? iterSetupName : iterSetupShortName;
            sb.AppendLine("Chosen Source: Iteration.IterationSetup");
            sb.AppendLine("Final Iteration Name: " + chosen);
            debug = sb.ToString();
            return chosen;
        }

        long? iterNo = GetLongProperty(Iteration, "IterationNumber");
        sb.AppendLine("Iteration.IterationNumber: " + (iterNo.HasValue ? iterNo.Value.ToString() : "(null)"));

        object model = Iteration != null ? Iteration.Container : null;
        sb.AppendLine("EngineeringModel exists: " + (model != null ? "true" : "false"));

        object modelSetup = GetProperty(model, "EngineeringModelSetup");
        sb.AppendLine("EngineeringModel.EngineeringModelSetup exists: " + (modelSetup != null ? "true" : "false"));

        System.Collections.IEnumerable list = GetEnumerableProperty(modelSetup, new string[] { "IterationSetup", "Iterations", "IterationSetups" });
        sb.AppendLine("IterationSetup list found: " + (list != null ? "true" : "false"));

        if (list != null)
        {
            sb.AppendLine("Candidates:");
            foreach (object setup in list)
            {
                long? sNo = GetLongProperty(setup, "IterationNumber");
                string sName = GetFirstNonEmptyProperty(setup, new string[] { "Name" });
                string sShort = GetFirstNonEmptyProperty(setup, new string[] { "ShortName" });
                sb.AppendLine("- IterationNumber=" + (sNo.HasValue ? sNo.Value.ToString() : "(null)") + " | Name=" + (sName ?? "") + " | ShortName=" + (sShort ?? ""));

                if (iterNo.HasValue && sNo.HasValue && sNo.Value == iterNo.Value)
                {
                    if (!string.IsNullOrWhiteSpace(sName) || !string.IsNullOrWhiteSpace(sShort))
                    {
                        string chosen = !string.IsNullOrWhiteSpace(sName) ? sName : sShort;
                        sb.AppendLine("Chosen Source: EngineeringModelSetup.IterationSetup match by IterationNumber");
                        sb.AppendLine("Final Iteration Name: " + chosen);
                        debug = sb.ToString();
                        return chosen;
                    }
                    else
                    {
                        string chosenNumber = "Iteration " + sNo.Value.ToString();
                        sb.AppendLine("Matched number, but no name on setup. Using numeric fallback.");
                        sb.AppendLine("Final Iteration Name: " + chosenNumber);
                        debug = sb.ToString();
                        return chosenNumber;
                    }
                }
            }
        }

        // If no list or no match, but IterationNumber exists → fallback to numeric
        if (iterNo.HasValue)
        {
            string numeric = "Iteration " + iterNo.Value.ToString();
            sb.AppendLine("No setup match found. Using numeric fallback.");
            sb.AppendLine("Final Iteration Name: " + numeric);
            debug = sb.ToString();
            return numeric;
        }

        // Nothing available
        sb.AppendLine("Chosen Source: None");
        sb.AppendLine("Final Iteration Name: (empty)");
        debug = sb.ToString();
        return "";
    }
}

public class MyDataSource : OptionDependentDataCollector
{
    public override object CreateDataObject()
    {
        // Select current option and initialize
        this.SelectOption();
        Variables.SetVariables(this.SelectedOption);

        // Hierarchy
        var hierarchy = new CategoryDecompositionHierarchy
            .Builder(this.Iteration)
            .AddLevel("SYS", "System")
            .AddLevel("SS", "Subsystem")
            .AddLevel("ASM", "Assembly")
            .AddLevel("COM", "Component")
            .Build();

        // Base table
        var table = new DataCollectorNodesCreator<RowRepresentation>()
            .GetTable(hierarchy, Variables.NestedElementTree);
        table.TableName = "MainData";

        // Required columns
        EnsureColumn(table, "ElementDefinitionName", typeof(string));
        EnsureColumn(table, "dyn_ModelName", typeof(string));
        EnsureColumn(table, "dyn_OptionName", typeof(string));
        EnsureColumn(table, "dyn_IterationNumber", typeof(string));
        EnsureColumn(table, "dbg_IterationResolution", typeof(string)); // one block debug

        // Fill missing ElementDefinitionName
        foreach (DataRow r in table.Rows)
        {
            string s = r["ElementDefinitionName"] == DBNull.Value ? null : Convert.ToString(r["ElementDefinitionName"]);
            if (string.IsNullOrWhiteSpace(s)) r["ElementDefinitionName"] = "";
        }

        // Compute names and debug
        string modelName = Variables.GetModelDisplayName();
        string optionName = Variables.OptionDisplayName;
        string debug;
        string IterationNumber = Variables.ResolveIterationNumberWithDebug(out debug);

        // Fill dyn_* per row + debug
        foreach (DataRow r in table.Rows)
        {
            r["dyn_ModelName"] = modelName;
            r["dyn_OptionName"] = optionName;
            r["dyn_IterationNumber"] = IterationNumber;
            r["dbg_IterationResolution"] = debug ?? "";
        }

        // Aggregate (preserve dyn_* and debug)
        DataTable aggregated = table.Clone();
        var grouped = table.AsEnumerable().GroupBy(r => new
        {
            System = aggregated.Columns.Contains("System") ? r.Field<string>("System") : null,
            Subsystem = aggregated.Columns.Contains("Subsystem") ? r.Field<string>("Subsystem") : null,
            Assembly = aggregated.Columns.Contains("Assembly") ? r.Field<string>("Assembly") : null,
            ElementDefinitionName = r.Field<string>("ElementDefinitionName"),
            dyn_ModelName = r.Field<string>("dyn_ModelName"),
            dyn_OptionName = r.Field<string>("dyn_OptionName"),
            dyn_IterationNumber = r.Field<string>("dyn_IterationNumber"),
            dbg_IterationResolution = r.Field<string>("dbg_IterationResolution")
        });

        foreach (var g in grouped)
        {
            var first = g.First();
            DataRow row = aggregated.NewRow();

            if (aggregated.Columns.Contains("System")) row["System"] = g.Key.System;
            if (aggregated.Columns.Contains("Subsystem")) row["Subsystem"] = g.Key.Subsystem;
            if (aggregated.Columns.Contains("Assembly")) row["Assembly"] = g.Key.Assembly;
            if (aggregated.Columns.Contains("ElementDefinitionName")) row["ElementDefinitionName"] = g.Key.ElementDefinitionName;

            row["dyn_ModelName"] = g.Key.dyn_ModelName;
            row["dyn_OptionName"] = g.Key.dyn_OptionName;
            row["dyn_IterationNumber"] = g.Key.dyn_IterationNumber;
            row["dbg_IterationResolution"] = g.Key.dbg_IterationResolution;

            double totalItems = 0d;
            foreach (var rr in g)
            {
                double? ni = rr.Field<double?>("NumberOfItems");
                totalItems += ni.HasValue ? ni.Value : 0d;
            }
            if (aggregated.Columns.Contains("NumberOfItems")) row["NumberOfItems"] = totalItems;

            if (aggregated.Columns.Contains("Mass")) row["Mass"] = first["Mass"];

            // Copy other columns from first
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "System","Subsystem","Assembly","ElementDefinitionName",
                "NumberOfItems","Mass","dyn_ModelName","dyn_OptionName","dyn_IterationNumber","dbg_IterationResolution"
            };
            foreach (DataColumn col in aggregated.Columns)
            {
                string name = col.ColumnName;
                if (skip.Contains(name)) continue;
                row[name] = first[name];
            }

            aggregated.Rows.Add(row);
        }

        DataSet ds = new DataSet();
        aggregated.TableName = "MainData";
        ds.Tables.Add(aggregated);
        return ds;
    }

    private static void EnsureColumn(DataTable t, string name, Type type)
    {
        if (!t.Columns.Contains(name)) t.Columns.Add(name, type);
    }
}

public class RowRepresentation : DataCollectorRow
{
    [CollectParentValues]
    public string MassModelPath
    {
        get
        {
            if (this.ElementBase is ElementDefinition)
            {
                if (Variables.Iteration != null && Variables.Iteration.TopElement != this.ElementBase)
                {
                    return null;
                }
                return this.ElementBase.ShortName + @"\m\\" + Variables.OptionShortName;
            }

            NestedElement nested = null;
            if (Variables.NestedElementTree != null)
            {
                nested = Variables.NestedElementTree.FirstOrDefault<NestedElement>(
                    x => x.GetElementUsage() == this.ElementBase
                );
            }

            return nested == null ? null : nested.ShortName + @"\m\\" + Variables.OptionShortName;
        }
    }

    public string ElementDefinitionName
    {
        get
        {
            var usage = this.ElementBase as ElementUsage;
            if (usage != null && usage.ElementDefinition != null)
            {
                string nm = GetNameSafe(usage.ElementDefinition);
                return string.IsNullOrWhiteSpace(nm) ? usage.ElementDefinition.ShortName : nm;
            }
            var def = this.ElementBase as ElementDefinition;
            if (def != null)
            {
                string nm = GetNameSafe(def);
                return string.IsNullOrWhiteSpace(nm) ? def.ShortName : nm;
            }
            string inst = GetNameSafe(this.ElementBase);
            return string.IsNullOrWhiteSpace(inst) ? this.ElementBase.ShortName : inst;
        }
    }

    private static string GetNameSafe(object obj)
    {
        if (obj == null) return null;
        try
        {
            var p = obj.GetType().GetProperty("Name");
            if (p == null) return null;
            var v = p.GetValue(obj, null);
            return v != null ? v.ToString() : null;
        }
        catch { return null; }
    }

    [DefinedThingShortName("m", "Mass")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterMass { get; set; }

    [DefinedThingShortName("n_items")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterNumberOfItems { get; set; }

    public double NumberOfItems
    {
        get
        {
            double val = this.parameterNumberOfItems != null ? this.parameterNumberOfItems.Value : 0D;
            return val == 0D ? 1D : val;
        }
    }
}
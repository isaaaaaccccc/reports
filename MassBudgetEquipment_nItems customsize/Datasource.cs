using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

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

        OptionDisplayName = GetFirstNonEmptyProperty(option, new string[] { "Name", "ShortName" });
        if (string.IsNullOrWhiteSpace(OptionDisplayName))
        {
            try { OptionDisplayName = option.ToString(); } catch { OptionDisplayName = ""; }
        }
        OptionShortName = GetFirstNonEmptyProperty(option, new string[] { "ShortName", "Name" });
        if (string.IsNullOrWhiteSpace(OptionShortName)) OptionShortName = OptionDisplayName;

        NestedElementTree = new NestedElementTreeGenerator().Generate(option).ToList();
    }

    // Reflection helpers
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

    // Iteration display: ONLY use IterationNumber.
    // 1) Iteration.IterationSetup.IterationNumber
    // 2) Else, first EngineeringModelSetup.IterationSetup.IterationNumber
    // 3) Else, empty
    public static string GetIterationDisplayFromNumberOnly()
    {
        object iterSetup = GetProperty(Iteration, "IterationSetup");
        long? iterSetupNumber = GetLongProperty(iterSetup, "IterationNumber");
        if (iterSetupNumber.HasValue) return "Iteration " + iterSetupNumber.Value.ToString();

        object model = Iteration != null ? Iteration.Container : null;
        object modelSetup = GetProperty(model, "EngineeringModelSetup");
        System.Collections.IEnumerable list = GetEnumerableProperty(modelSetup, new string[] { "IterationSetup", "Iterations", "IterationSetups" });
        if (list != null)
        {
            foreach (object item in list)
            {
                long? firstNumber = GetLongProperty(item, "IterationNumber");
                if (firstNumber.HasValue) return "Iteration " + firstNumber.Value.ToString();
                break; // only first
            }
        }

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

        // Base table (populated from RowRepresentation)
        var table = new DataCollectorNodesCreator<RowRepresentation>()
            .GetTable(hierarchy, Variables.NestedElementTree);
        table.TableName = "MainData";

        // Required columns
        EnsureColumn(table, "ElementDefinitionName", typeof(string));
        EnsureColumn(table, "dyn_ModelName", typeof(string));
        EnsureColumn(table, "dyn_OptionName", typeof(string));
        EnsureColumn(table, "dyn_IterationName", typeof(string));

        // Ensure Mass column exists (final chosen value will be written here)
        EnsureColumn(table, "Mass", typeof(double));
        // Optional DryMass column (RowRepresentation exposes DryMass)
        if (!table.Columns.Contains("DryMass"))
        {
            table.Columns.Add("DryMass", typeof(double));
        }

        // Clean ElementDefinitionName
        foreach (DataRow r in table.Rows)
        {
            string s = r["ElementDefinitionName"] == DBNull.Value ? null : Convert.ToString(r["ElementDefinitionName"]);
            if (string.IsNullOrWhiteSpace(s)) r["ElementDefinitionName"] = "";
        }

        // Header values
        string modelName = Variables.GetModelDisplayName();
        string optionName = Variables.OptionDisplayName;
        string iterationName = Variables.GetIterationDisplayFromNumberOnly();

        // Component-level mass resolution per row
        foreach (DataRow r in table.Rows)
        {
            r["dyn_ModelName"] = modelName;
            r["dyn_OptionName"] = optionName;
            r["dyn_IterationName"] = iterationName;

            bool hasMassCol = table.Columns.Contains("Mass");
            bool hasDryMassCol = table.Columns.Contains("DryMass");

            double massVal = 0d;
            double dryMassVal = 0d;
            bool hasMassVal = false;
            bool hasDryMassVal = false;

            // Read Mass value (any value counts as present)
            if (hasMassCol)
            {
                object mv = r["Mass"];
                if (mv != null && mv != DBNull.Value)
                {
                    try { massVal = Convert.ToDouble(mv); hasMassVal = true; } catch { hasMassVal = false; }
                }
            }

            // Read DryMass value; only consider present if > 0
            if (hasDryMassCol)
            {
                object dv = r["DryMass"];
                if (dv != null && dv != DBNull.Value)
                {
                    try
                    {
                        dryMassVal = Convert.ToDouble(dv);
                        hasDryMassVal = (dryMassVal > 0d);
                    }
                    catch
                    {
                        hasDryMassVal = false;
                    }
                }
            }

            // Decision:
            // - If DryMass has a non-zero value → use DryMass.
            // - Else if Mass has any value → use Mass.
            // - Else → 0.
            double finalMass = 0d;
            if (hasDryMassVal)
            {
                finalMass = dryMassVal;
            }
            else if (hasMassVal)
            {
                finalMass = massVal;
            }
            else
            {
                finalMass = 0d;
            }

            r["Mass"] = finalMass;
        }

        // Aggregate (preserve dyn_* columns)
        DataTable aggregated = table.Clone();
        var grouped = table.AsEnumerable().GroupBy(r => new
        {
            System = aggregated.Columns.Contains("System") ? r.Field<string>("System") : null,
            Subsystem = aggregated.Columns.Contains("Subsystem") ? r.Field<string>("Subsystem") : null,
            Assembly = aggregated.Columns.Contains("Assembly") ? r.Field<string>("Assembly") : null,
            ElementDefinitionName = r.Field<string>("ElementDefinitionName"),
            dyn_ModelName = r.Field<string>("dyn_ModelName"),
            dyn_OptionName = r.Field<string>("dyn_OptionName"),
            dyn_IterationName = r.Field<string>("dyn_IterationName")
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
            row["dyn_IterationName"] = g.Key.dyn_IterationName;

            // Sum NumberOfItems
            double totalItems = 0d;
            foreach (var rr in g)
            {
                double? ni = rr.Field<double?>("NumberOfItems");
                totalItems += ni.HasValue ? ni.Value : 0d;
            }
            if (aggregated.Columns.Contains("NumberOfItems")) row["NumberOfItems"] = totalItems;

            // Mass: already resolved per-row; keep first's per-item mass
            if (aggregated.Columns.Contains("Mass")) row["Mass"] = first["Mass"];
            if (aggregated.Columns.Contains("DryMass")) row["DryMass"] = first.Table.Columns.Contains("DryMass") ? first["DryMass"] : DBNull.Value;

            // Copy other columns from first
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "System","Subsystem","Assembly","ElementDefinitionName",
                "NumberOfItems","Mass","DryMass","dyn_ModelName","dyn_OptionName","dyn_IterationName"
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

    // Parameters:
    // - Mass: shortname "m", display "Mass"
    // - Dry Mass: shortname "mass_dry", display "dry mass", symbol "m_dry"
    [DefinedThingShortName("m", "Mass")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterMass { get; set; }

    [DefinedThingShortName("mass_dry", "dry mass")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterDryMass { get; set; }

    [DefinedThingShortName("n_items")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterNumberOfItems { get; set; }

    // Expose raw values so the DataCollector can populate table columns
    public double Mass
    {
        get
        {
            try
            {
                return this.parameterMass != null ? this.parameterMass.Value : 0D;
            }
            catch
            {
                return 0D;
            }
        }
    }

    public double DryMass
    {
        get
        {
            try
            {
                return this.parameterDryMass != null ? this.parameterDryMass.Value : 0D;
            }
            catch
            {
                return 0D;
            }
        }
    }

    public double NumberOfItems
    {
        get
        {
            double val = this.parameterNumberOfItems != null ? this.parameterNumberOfItems.Value : 0D;
            return val == 0D ? 1D : val;
        }
    }
}
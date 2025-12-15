using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

using CDP4Reporting.DataCollection;
using CDP4Reporting.Utilities;

using CDP4Common.EngineeringModelData;

public class MyDataSource : OptionDependentDataCollector
{
    // ===== CONFIG: edit these names to match your model =====
    private const string SubsystemName = "Propulsion";

    // Components (example rows) – extend this list as needed
    private static readonly List<ComponentSpec> Components = new List<ComponentSpec>
    {
        // Example: "4.4-N ACS Thruster"
        new ComponentSpec
        {
            DisplayName = "4.4-N ACS Thruster",
            ComponentElementShortName = "ACS",           // the element you use in Excel: ACS.P_on.peak / ACS.P_on.nominal
            Quantity = 12,
            ComponentMarginPercent = 5,

            PeakPowerParamShortName = "P_on_peak",      // <-- map this to your actual parameter type shortname
            NominalPowerParamShortName = "P_on_nominal" // <-- map this to your actual parameter type shortname

            // Average power is defined per-mode below (because it depends on TCM list + subparameter)
        },

        // Add more components here...
    };

    // Modes: each mode defines which TCMs to use and which duty-cycle “channel” (sub-parameter) to pick
    private static readonly List<ModeSpec> Modes = new List<ModeSpec>
    {
        new ModeSpec
        {
            ModeName = "Mode 1",
            DutyCycleElements = new [] { "TCM5", "TCM6", "TCM10", "TCM12", "TCM15", "TCM16", "TCM19" },
            // In your Excel: TCMx.duty_cyc.ACS_thruster_average
            DutyCycleParamShortName = "duty_cycle",                 // parameter type shortname on each TCM
            DutyCycleChannelShortName = "ACS_thruster_average"      // sub-parameter or “component” inside the compound
        },
        new ModeSpec
        {
            ModeName = "Mode 2",
            DutyCycleElements = new [] { "TCM5", "TCM6", "TCM10", "TCM12", "TCM15", "TCM16", "TCM19" },
            DutyCycleParamShortName = "duty_cycle",
            DutyCycleChannelShortName = "ACS_thruster_average"
        },
        new ModeSpec
        {
            ModeName = "Mode 3",
            DutyCycleElements = new [] { "TCM5", "TCM6", "TCM10", "TCM12", "TCM15", "TCM16", "TCM19" },
            DutyCycleParamShortName = "duty_cycle",
            DutyCycleChannelShortName = "ACS_thruster_average"
        },
        new ModeSpec
        {
            ModeName = "Idle",
            DutyCycleElements = new [] { "TCM5", "TCM6", "TCM10", "TCM12", "TCM15", "TCM16", "TCM19" },
            DutyCycleParamShortName = "duty_cycle",
            DutyCycleChannelShortName = "ACS_thruster_average"
        }
    };

    public override object CreateDataObject()
    {
        this.SelectOption();
        Option option = this.SelectedOption;

        // Build output table (this is what DevExpress binds to)
        DataTable t = BuildOutputTable();

        // Pre-index all elements by ShortName for fast lookup
        var allElements = this.Iteration.Element.ToList();
        var byShortName = allElements
            .Where(e => e != null && !string.IsNullOrWhiteSpace(e.ShortName))
            .GroupBy(e => e.ShortName)
            .ToDictionary(g => g.Key, g => g.First());

        foreach (var mode in Modes)
        {
            foreach (var comp in Components)
            {
                // 1) Peak Power (w/o margin) = Component.P_on.peak
                double peakNoMargin = GetElementParameterDouble(
                    byShortName, option,
                    comp.ComponentElementShortName,
                    comp.PeakPowerParamShortName,
                    compoundChannelShortName: null);

                // 2) Avg Power (w/o margin) = MAX(TCM*.duty_cycle.<channel>) * Component.P_on.nominal
                double nominal = GetElementParameterDouble(
                    byShortName, option,
                    comp.ComponentElementShortName,
                    comp.NominalPowerParamShortName,
                    compoundChannelShortName: null);

                double maxDuty = 0d;
                foreach (var tcm in mode.DutyCycleElements)
                {
                    double dc = GetElementParameterDouble(
                        byShortName, option,
                        tcm,
                        mode.DutyCycleParamShortName,
                        compoundChannelShortName: mode.DutyCycleChannelShortName);

                    if (dc > maxDuty) maxDuty = dc;
                }

                double avgNoMargin = maxDuty * nominal;

                // With margin
                double factor = 1.0 + (comp.ComponentMarginPercent / 100.0);
                double peakWithMargin = peakNoMargin * factor;
                double avgWithMargin = avgNoMargin * factor;

                DataRow r = t.NewRow();
                r["Subsystem"] = SubsystemName;
                r["Mode"] = mode.ModeName;
                r["Component"] = comp.DisplayName;
                r["Quantity"] = comp.Quantity;
                r["ComponentMarginPercent"] = comp.ComponentMarginPercent;
                r["PeakNoMargin"] = peakNoMargin;
                r["PeakWithMargin"] = peakWithMargin;
                r["AvgNoMargin"] = avgNoMargin;
                r["AvgWithMargin"] = avgWithMargin;
                t.Rows.Add(r);
            }

            // OPTIONAL: add subtotal rows like Excel (Total without margin / Total)
            AddModeTotals(t, mode.ModeName);
        }

        DataSet ds = new DataSet();
        ds.Tables.Add(t);
        return ds;
    }

    private static DataTable BuildOutputTable()
    {
        DataTable t = new DataTable("MainData");
        t.Columns.Add("Subsystem", typeof(string));
        t.Columns.Add("Mode", typeof(string));
        t.Columns.Add("Component", typeof(string));
        t.Columns.Add("Quantity", typeof(double));
        t.Columns.Add("ComponentMarginPercent", typeof(double));
        t.Columns.Add("PeakNoMargin", typeof(double));
        t.Columns.Add("PeakWithMargin", typeof(double));
        t.Columns.Add("AvgNoMargin", typeof(double));
        t.Columns.Add("AvgWithMargin", typeof(double));

        // For formatting / grouping subtotal lines
        t.Columns.Add("RowType", typeof(string)); // "Item" or "TotalNoMargin" or "Total"
        return t;
    }

    private static void AddModeTotals(DataTable t, string modeName)
    {
        // Sum Quantity*Power, like your Excel “Total w/o margin”
        double peakNo = 0d, peakWith = 0d, avgNo = 0d, avgWith = 0d;

        foreach (DataRow r in t.Rows)
        {
            if (!StringEquals(r["Mode"], modeName)) continue;
            if (!StringEquals(r["RowType"], null) && !StringEquals(r["RowType"], "Item")) continue;

            double qty = SafeDouble(r["Quantity"]);
            peakNo += qty * SafeDouble(r["PeakNoMargin"]);
            peakWith += qty * SafeDouble(r["PeakWithMargin"]);
            avgNo += qty * SafeDouble(r["AvgNoMargin"]);
            avgWith += qty * SafeDouble(r["AvgWithMargin"]);
        }

        var totalNo = t.NewRow();
        totalNo["Subsystem"] = "";
        totalNo["Mode"] = modeName;
        totalNo["Component"] = "Total without margin";
        totalNo["Quantity"] = DBNull.Value;
        totalNo["ComponentMarginPercent"] = DBNull.Value;
        totalNo["PeakNoMargin"] = peakNo;
        totalNo["PeakWithMargin"] = peakWith; // you can leave blank if you want “w/o margin” line to show only no-margin
        totalNo["AvgNoMargin"] = avgNo;
        totalNo["AvgWithMargin"] = avgWith;
        totalNo["RowType"] = "TotalNoMargin";
        t.Rows.Add(totalNo);
    }

    // ===== Value lookup helpers =====
    // This is intentionally reflection-based so it survives variations in value-set classes in the report host.

    private static double GetElementParameterDouble(
        Dictionary<string, ElementBase> byShortName,
        Option option,
        string elementShortName,
        string parameterTypeShortName,
        string compoundChannelShortName)
    {
        if (string.IsNullOrWhiteSpace(elementShortName) || string.IsNullOrWhiteSpace(parameterTypeShortName))
            return 0d;

        ElementBase element;
        if (!byShortName.TryGetValue(elementShortName, out element) || element == null)
            return 0d;

        // ElementDefinition holds Parameter list; ElementUsage points to ElementDefinition
        ElementDefinition def = element as ElementDefinition;
        if (def == null)
        {
            var usage = element as ElementUsage;
            if (usage != null) def = usage.ElementDefinition;
        }
        if (def == null) return 0d;

        // Find Parameter by ParameterType.ShortName
        var param = def.Parameter != null
            ? def.Parameter.FirstOrDefault(p =>
                p != null &&
                p.ParameterType != null &&
                string.Equals(p.ParameterType.ShortName, parameterTypeShortName, StringComparison.OrdinalIgnoreCase))
            : null;

        if (param == null) return 0d;

        // Get the value-set for the selected option (best-effort)
        // Many models store values in ValueSet/ValueSetValues collections; we handle both.
        return ReadDoubleFromParameter(param, option, compoundChannelShortName);
    }

    private static double ReadDoubleFromParameter(Parameter p, Option option, string compoundChannelShortName)
    {
        // Common CDP4 patterns:
        // - p.ValueSet (list of ParameterValueSet)
        // - Each value set has e.g. "ActualValue" or "Computed" or "Published"
        // - For compound params, there can be a "Value" collection keyed by component shortname
        //
        // We do a best-effort reflection walk; if your model stores differently,
        // tell me the exact parameter type (simple/compound/state dependent) and I’ll adapt.

        try
        {
            var valueSetsObj = GetProp(p, "ValueSet") ?? GetProp(p, "ValueSetValues") ?? GetProp(p, "ParameterValueSet");
            var valueSets = valueSetsObj as System.Collections.IEnumerable;
            if (valueSets == null) return 0d;

            foreach (var vs in valueSets)
            {
                if (vs == null) continue;

                // Option-dependent check if available
                var opt = GetProp(vs, "ActualOption") ?? GetProp(vs, "Option");
                if (opt != null && option != null)
                {
                    var optId = GetProp(opt, "Iid");
                    var selId = GetProp(option, "Iid");
                    if (optId != null && selId != null && !optId.Equals(selId))
                        continue;
                }

                // If compound channel requested, try to find it
                if (!string.IsNullOrWhiteSpace(compoundChannelShortName))
                {
                    var comps = GetProp(vs, "Manual") ?? GetProp(vs, "ActualValue") ?? GetProp(vs, "Value");
                    // Sometimes compound is a dictionary-like enumerable
                    double compoundVal = TryReadCompound(comps, compoundChannelShortName);
                    if (compoundVal != 0d) return compoundVal;
                }

                // Simple numeric: try common properties
                double v =
                    TryReadDouble(GetProp(vs, "Manual")) ??
                    TryReadDouble(GetProp(vs, "ActualValue")) ??
                    TryReadDouble(GetProp(vs, "Published")) ??
                    TryReadDouble(GetProp(vs, "Value")) ??
                    (double?)null ?? 0d;

                if (v != 0d) return v;
            }
        }
        catch { }

        return 0d;
    }

    private static double TryReadCompound(object compoundObj, string channelShortName)
    {
        if (compoundObj == null) return 0d;

        // If it's directly numeric
        var d = TryReadDouble(compoundObj);
        if (d.HasValue) return d.Value;

        // If enumerable of key/value-like items
        var en = compoundObj as System.Collections.IEnumerable;
        if (en == null) return 0d;

        foreach (var item in en)
        {
            if (item == null) continue;
            var key = GetProp(item, "Key") ?? GetProp(item, "ShortName") ?? GetProp(item, "Name");
            var keyStr = key != null ? key.ToString() : "";
            if (!string.Equals(keyStr, channelShortName, StringComparison.OrdinalIgnoreCase)) continue;

            var val = GetProp(item, "Value") ?? GetProp(item, "Manual") ?? GetProp(item, "ActualValue");
            var dv = TryReadDouble(val);
            if (dv.HasValue) return dv.Value;
        }

        return 0d;
    }

    private static object GetProp(object obj, string name)
    {
        if (obj == null) return null;
        try
        {
            var p = obj.GetType().GetProperty(name);
            return p != null ? p.GetValue(obj, null) : null;
        }
        catch { return null; }
    }

    private static double? TryReadDouble(object obj)
    {
        if (obj == null) return null;
        try
        {
            if (obj is double) return (double)obj;
            if (obj is float) return Convert.ToDouble(obj);
            if (obj is int) return Convert.ToDouble(obj);
            if (obj is long) return Convert.ToDouble(obj);
            var s = obj.ToString();
            double v;
            return double.TryParse(s, out v) ? (double?)v : null;
        }
        catch { return null; }
    }

    private static double SafeDouble(object o)
    {
        if (o == null || o == DBNull.Value) return 0d;
        try { return Convert.ToDouble(o); } catch { return 0d; }
    }

    private static bool StringEquals(object a, string b)
    {
        string sa = a == null || a == DBNull.Value ? null : Convert.ToString(a);
        return string.Equals(sa, b, StringComparison.OrdinalIgnoreCase);
    }

    private class ComponentSpec
    {
        public string DisplayName;
        public string ComponentElementShortName;
        public double Quantity;
        public double ComponentMarginPercent;
        public string PeakPowerParamShortName;
        public string NominalPowerParamShortName;
    }

    private class ModeSpec
    {
        public string ModeName;
        public string[] DutyCycleElements;
        public string DutyCycleParamShortName;
        public string DutyCycleChannelShortName;
    }
}

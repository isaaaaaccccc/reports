/// <summary>
/// the using statements needed for all code to work
/// </summary>
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;

using CDP4Reporting.DataCollection;
using CDP4Reporting.Parameters;
using CDP4Reporting.Utilities;

using CDP4Common.EngineeringModelData;
using CDP4Common.SiteDirectoryData;
using CDP4Common.Helpers;

/// <summary>
/// A general static helper class
/// </summary>
public static class Variables
{
    /// <summary>
    /// The list of elements.
    /// </summary>
    public static List<NestedElement> NestedElementTree;

    /// <summary>
    /// The selected option's shortname
    /// </summary>
    public static string OptionShortName = "";

    /// <summary>
    /// The current Iteration
    /// </summary>
    public static Iteration Iteration;


    /// <summary>
    /// Initializes the variables for a specific Option.
    /// </summary>
    public static void SetVariables(Option option) 
    {
        if (option != null) 
        {
            Iteration = (Iteration)option.Container;
            OptionShortName = option.ShortName;

            // Get the tree of NestedElements for the selected Option.
            NestedElementTree = new NestedElementTreeGenerator().Generate(option).ToList();
        }
    }
}

/// <summary>
/// Class that defines in the actual data source
/// Exactly one class that implements IDataCollector should be available in the code editor.
/// </summary>
public class MyDataSource : OptionDependentDataCollector
{
    /// <summary>
    /// A must override method that returns the actual data object.
    /// A data object could be anything, except a dynamic/ExpandoObject type.
    /// </summary>
    /// <returns>
    /// The data as an object.
    /// </returns>
    public override object CreateDataObject()
    {
        //---------------------------------------------------
        // Select an Option from the current Iteration.
        // this.SelectedOption is a method of the abstract OptionDependentDataCollector class
        // After selection the SelectedOption property will be set.
        //---------------------------------------------------
        this.SelectOption();
        var option = this.SelectedOption;
        Variables.SetVariables(option);
        //---------------------------------------------------




        //---------------------------------------------------
        // Create CategoryDecompositionHierarchy instances that read all elements in the ProductTree that 
        // comply to the Hierarchy of categories defined here.
        // The fieldnames in the result DataSource are overwritten (second parameter of AddLevel method).
        //---------------------------------------------------
        var mainHierarchy = new CategoryDecompositionHierarchy
            .Builder(this.Iteration)
            .AddLevel("SYS", "System")
           	.AddLevel("SS", "Subsystem", 2)
            .AddLevel("EQT", "Equipment")
            .Build();
        //---------------------------------------------------




        //---------------------------------------------------
        // Build the DataTables 
        //---------------------------------------------------
        var mainDataSource = 
            new DataCollectorNodesCreator<RowRepresentation>()
                .GetTable(mainHierarchy, Variables.NestedElementTree);
                
        mainDataSource.TableName = "MainData";
        //---------------------------------------------------




        //---------------------------------------------------
        // Create the DataSet that will be returned by this CreateDataObject method.
        //---------------------------------------------------
        var dataSet = new DataSet();
        //---------------------------------------------------



        //---------------------------------------------------
        // Add tables to the DataSet.
        //---------------------------------------------------
        dataSet.Tables.Add(mainDataSource);
    	//---------------------------------------------------

        return dataSet;
    }
}


/// <summary>
/// Class that defines the row representation for the main data.
/// </summary>
public class RowRepresentation : DataCollectorRow
{
    /// <summary>
    /// The Parameter classes. 
    /// Need to be public.
    /// </summary>
    [CollectParentValues]
	public string MassModelPath
    {
        get
        {
            if (this.ElementBase is ElementDefinition)
            {
                return Variables.Iteration.TopElement != this.ElementBase ? null : this.ElementBase.ShortName + @"\m\\" + Variables.OptionShortName;
            }
            
            var nestedElement = Variables.NestedElementTree.FirstOrDefault<NestedElement>(x => x.GetElementUsage() == this.ElementBase);
            return nestedElement == null ? null : nestedElement.ShortName + @"\m\\" + Variables.OptionShortName;
        }
    }


   	[DefinedThingShortName("m", "Mass")]
   	public DataCollectorDoubleParameter<RowRepresentation> parameterMass {get; set;}    
   	
   	[DefinedThingShortName("n_items")]
	public DataCollectorDoubleParameter<RowRepresentation> parameterNumberOfItems { get; set; }


	//public string System { get { return "System"; } }
	
	//public string Subsystem_1 { get { return "Subsystem1"; } }

	//public string Subsystem_2 { get { return "Subsystem2"; } }
	
   	[DefinedThingShortName("mass_margin", "MassMargin")]
   	public DataCollectorDoubleParameter<RowRepresentation> parameterMassMargin {get; set;}    
   	
   	// Gets the number of items and returns 1 if it is 0
	public double NumberOfItems
	{
		get { return this.parameterNumberOfItems.Value == 0D ? 1D : this.parameterNumberOfItems.Value; }
	}
   	
   	public double TotalMass
   	{
   		get 
   		{
   			return this.parameterMass.Value * (1 + (this.parameterMassMargin.Value / 100));
   		}
   	}


}        

/// <summary>
/// A class that is used to build Report Parameters and optional a specific filter string 
/// at the report level. 
/// </summary>
public class MyParameters : ReportingParameters 
{
    /// <summary>
    /// Creates a list of report reporting parameter that should dynamically be added to the 
    /// Report Designer's report parameter list.
    /// </summary>
    public override IEnumerable<IReportingParameter> CreateParameters(object dataSource, IDataCollector dataCollector) {
        var list = new List<IReportingParameter>();
        var optionDependentDataCollector = dataCollector as IOptionDependentDataCollector;

        // Get the selected option. 
        var optionName = optionDependentDataCollector.SelectedOption.Name;

        // Create a dynamic parameter for use in the report header
        var optionNameParameter = new ReportingParameter(
                    "OptionName", 
                    typeof(string), 
                    optionName);
        optionNameParameter.Visible = false;
        list.Add(optionNameParameter);

        // Get the selected iteration. 
        var iterationName = "Iteration " + optionDependentDataCollector.Iteration.IterationSetup.IterationNumber.ToString();

        // Create a dynamic parameter for use in the report header
        var iterationNameParameter = new ReportingParameter(
                    "IterationName", 
                    typeof(string), 
                    iterationName);
        iterationNameParameter.Visible = false;
        list.Add(iterationNameParameter);


        // Get the selected iteration. 
        var modelName = ((EngineeringModel)optionDependentDataCollector.Iteration.Container).EngineeringModelSetup.Name;

        // Create a dynamic parameter for use in the report header
        var engineeringModelNameParameter = new ReportingParameter(
                    "ModelName", 
                    typeof(string), 
                    modelName);
        engineeringModelNameParameter.Visible = false;
        list.Add(engineeringModelNameParameter);

        return list;
    }
}

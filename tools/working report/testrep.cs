// --------------------------------------------------------------------------------------------------------------------
//
// Copyright (c) 2015-2025 Starion Group S.A.
//
// Author: Isaac
//
// This file is part the COMET-Reports repository
//
// The COMET-Reports are free software; you can redistribute it and/or
// modify it under the terms of the GNU Lesser General Public
// License as published by the Free Software Foundation; either
// version 3 of the License, or any later version.
//
// The COMET-Reports are distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
// Lesser General Public License for more details.
//
// You should have received a copy of the GNU Lesser General Public License
// along with this program; if not, write to the Free Software Foundation,
// Inc., 51 Franklin Street, Fifth Floor, Boston, MA 02110-1301, USA.
//
// --------------------------------------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using CDP4Reporting.DataCollection;
using CDP4Reporting.Parameters;
using CDP4Common.EngineeringModelData;
using CDP4Common.SiteDirectoryData;
using CDP4Common.Helpers;

/// <summary>
/// Static helper class for variables and paths
/// </summary>
public static class Variables
{
    /// <summary>
    /// The model name to filter
    /// </summary>
    public const string ModelName = "test-Isaac";
    
    /// <summary>
    /// The model short name to filter
    /// </summary>
    public const string ModelShortName = "test";
    
    /// <summary>
    /// List of NestedParameters to be used in this report
    /// </summary>
    public static List<NestedParameter> NestedParameters;
    
    /// <summary>
    /// List of NestedElements to be used in this report
    /// </summary>
    public static List<NestedElement> NestedElements;
    
    /// <summary>
    /// Initialize the Variables using an Option
    /// </summary>
    public static void SetVariables(Option option)
    {
        if (option != null)
        {
            // Get the tree of NestedElements for the selected Option
            NestedElements = new NestedElementTreeGenerator().Generate(option).ToList();
            
            // Get all contained NestedParameters from the tree of NestedElements
            NestedParameters = new NestedElementTreeGenerator().GetNestedParameters(option).ToList();
        }
    }
}

/// <summary>
/// Class that defines the actual data source
/// Exactly one class that implements IDataCollector should be available
/// </summary>
public class MyDataSource : OptionDependentDataCollector
{
    /// <summary>
    /// Creates the data object - returns the actual data
    /// </summary>
    public override object CreateDataObject()
    {
        // Verify we're using the correct model
        var engineeringModel = this.Iteration.Container as EngineeringModel;
        if (engineeringModel != null)
        {
            var modelSetup = engineeringModel.EngineeringModelSetup;
            if (modelSetup != null)
            {
                if (modelSetup.Name != Variables.ModelName || modelSetup.ShortName != Variables.ModelShortName)
                {
                    throw new Exception(string.Format(
                        "This report requires model '{0}' (shortname: '{1}'). Current model: '{2}' (shortname: '{3}')",
                        Variables.ModelName,
                        Variables.ModelShortName,
                        modelSetup.Name,
                        modelSetup.ShortName));
                }
            }
        }
        
        // Explicitly select the first option (you can modify this to select by name)
        var option = this.Iteration.Option.FirstOrDefault();
        
        if (option == null)
        {
            throw new Exception("No option found in the iteration");
        }
        
        // Set up variables
        Variables.SetVariables(option);
        
        // Create hierarchy - EXACT ESA PATTERN
        // Uses simple category names: Missions, Segments, SYS, SS, ASM, COM
        // Create these categories in Site Directory first!
        var hierarchy = new CategoryDecompositionHierarchy
            .Builder(this.Iteration)
            .AddLevel("Missions")
            .AddLevel("Segments")
            .AddLevel("SYS", "SystemName")
            .AddLevel("SS", "SubsystemName")
            .AddLevel("ASM", "AssemblyName")
            .AddLevel("COM", "ComponentName")
            .Build();
        
        // Create DataTable - EXACT ESA PATTERN
        var resultDataSource = new DataCollectorNodesCreator<RowRepresentation>()
            .GetTable(hierarchy, Variables.NestedElements);
        
        // Create DataSet - EXACT ESA PATTERN
        var dataSet = new DataSet();
        
        // Sort and add table - EXACT ESA PATTERN
        var newView = new DataView(resultDataSource);
        newView.Sort = "Missions ASC, Segments ASC, SystemName ASC, SubsystemName ASC, AssemblyName ASC, ComponentName ASC";
        
        var newTable = newView.ToTable();
        newTable.TableName = "MassBudgetData";
        
        dataSet.Tables.Add(newTable);
        
        return dataSet;
    }
}

/// <summary>
/// Class that defines the row representation
/// Every property that has a public getter will be used in the result datasource
/// This is EXACTLY the same structure as the ESA report
/// </summary>
public class RowRepresentation : DataCollectorRow
{
    /// <summary>
    /// The mass parameter (m)
    /// </summary>
    [DefinedThingShortName("m", "MassWithoutMargin")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterMass { get; set; }
    
    /// <summary>
    /// The mass margin parameter (mass_margin)
    /// </summary>
    [DefinedThingShortName("mass_margin", "MassMargin")]
    [CollectParentValues]
    public DataCollectorDoubleParameter<RowRepresentation> parameterMassMargin { get; set; }
    
    /// <summary>
    /// The number of items parameter (n_items)
    /// </summary>
    [DefinedThingShortName("n_items")]
    public DataCollectorDoubleParameter<RowRepresentation> parameterNumberOfItems { get; set; }
    
    /// <summary>
    /// Gets the number of items and returns 1 if it is 0
    /// </summary>
    public double NumberOfItems
    {
        get { return this.parameterNumberOfItems.Value == 0D ? 1D : this.parameterNumberOfItems.Value; }
    }
    
    /// <summary>
    /// The implementation of the Mass property/column in the result datasource
    /// Includes the calculated margin
    /// </summary>
    public double Mass
    {
        get { return this.parameterMass.Value * (100 + this.parameterMassMargin.Value) / 100; }
    }
    
    /// <summary>
    /// The implementation of the OwnerShortName property/column in the result datasource
    /// this.ElementBaseOwner is a default property of the abstract DataCollectorRow class
    /// </summary>
    public string OwnerShortName
    {
        get { return this.ElementBaseOwner.ShortName; }
    }
    
    /// <summary>
    /// The implementation of the OwnerName property/column in the result datasource
    /// this.ElementBaseOwner is a default property of the abstract DataCollectorRow class
    /// </summary>
    public string OwnerName
    {
        get { return this.ElementBaseOwner.Name; }
    }
}

/// <summary>
/// A class that is used to build Report Parameters
/// This is EXACTLY the same structure as the ESA report
/// </summary>
public class MyParameters : ReportingParameters
{
    /// <summary>
    /// Creates a list of report parameters that should dynamically be added to the
    /// Report Designer's report parameter list
    /// </summary>
    public override IEnumerable<IReportingParameter> CreateParameters(object dataSource, IDataCollector dataCollector)
    {
        var list = new List<IReportingParameter>();
        
        var optionDependentDataCollector = dataCollector as IOptionDependentDataCollector;
        
        if (optionDependentDataCollector == null)
        {
            return list;
        }
        
        // Get the selected option
        var option = optionDependentDataCollector.SelectedOption;
        
        if (option == null)
        {
            return list;
        }
        
        // Get the selected option's name
        var optionName = option.Name;
        
        // Create a dynamic parameter for use in the report header
        var optionNameParameter = new ReportingParameter(
            "OptionName",
            typeof(string),
            optionName);
        optionNameParameter.Visible = false;
        list.Add(optionNameParameter);
        
        // Parameter for model name (hidden, for reference)
        var modelNameParameter = new ReportingParameter(
            "ModelName",
            typeof(string),
            Variables.ModelName);
        modelNameParameter.Visible = false;
        list.Add(modelNameParameter);
        
        // User-adjustable mass margin percentage (default: 20%)
        var massMarginParameter = new ReportingParameter(
            "MassMarginPercentage",
            typeof(double),
            20.0);
        list.Add(massMarginParameter);
        
        // Report title parameter
        var titleParameter = new ReportingParameter(
            "ReportTitle",
            typeof(string),
            "Hierarchical Mass Budget Report");
        list.Add(titleParameter);
        
        // Report date parameter
        var dateParameter = new ReportingParameter(
            "ReportDate",
            typeof(DateTime),
            DateTime.Now);
        list.Add(dateParameter);
        
        return list;
    }
}
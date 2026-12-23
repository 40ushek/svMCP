using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Tekla.Structures;
using Tekla.Structures.Filtering;
using Tekla.Structures.Filtering.Categories;

namespace TeklaMcpServer.Api.Filtering
{
	public class FilterHelper
	{
		public static BinaryFilterExpressionCollection BuildFilterExpressionsWithParentheses(string filterCriteria)
		{
			if (string.IsNullOrWhiteSpace(filterCriteria))
			{
				throw new ArgumentException("Filter criteria cannot be null or empty.", "filterCriteria");
			}
			if (!filterCriteria.Contains("(") && !filterCriteria.Contains(")"))
			{
				return BuildFilterExpressionsFromArray(ConvertFilterStringToJArray(filterCriteria));
			}
			FilterTokenizer tokenizer = new FilterTokenizer();
			List<Token> tokens = tokenizer.Tokenize(filterCriteria);
			FilterExpressionParser parser = new FilterExpressionParser();
			FilterNode ast = parser.Parse(tokens);
			FilterAstBuilder builder = new FilterAstBuilder();
			return builder.BuildFromAst(ast);
		}

		public static BinaryFilterExpression CreateFilterExpressionPublic(string category, string property, string operatorStr, string value)
		{
			return CreateFilterExpression(category, property, operatorStr, value);
		}

		public static JsonArray ConvertFilterStringToJArray(string filterCriteria)
		{
			JsonArray expressionsArray = new JsonArray();
			string[] ruleStrings = filterCriteria.Split(new char[1] { ';' }, StringSplitOptions.RemoveEmptyEntries);
			string[] array = ruleStrings;
			foreach (string ruleString in array)
			{
				if (string.IsNullOrWhiteSpace(ruleString))
				{
					continue;
				}
				string[] components = (from s in ruleString.Split('|')
					select s.Trim()).ToArray();
				if (components.Length < 4)
				{
					throw new FilterExpressionException("Invalid expression format: " + ruleString);
				}
				JsonObject expressionObject = new JsonObject
				{
					["category"] = components[0],
					["property"] = components[1],
					["operator"] = components[2],
					["value"] = components[3]
				};
				if (components.Length > 4)
				{
					expressionObject["logicalOperator"] = components[4];
				}
				expressionsArray.Add(expressionObject);
			}
			return expressionsArray;
		}

		public static BinaryFilterExpressionCollection BuildFilterExpressionsFromArray(object expressionsArgument)
		{
			BinaryFilterExpressionCollection expressions = new BinaryFilterExpressionCollection();
			List<Dictionary<string, object>> expressionList = new List<Dictionary<string, object>>();
			JsonArray? jsonArray = null;
			if (expressionsArgument is string jsonString)
			{
				jsonArray = JsonNode.Parse(jsonString)?.AsArray();
			}
			else if (expressionsArgument is JsonArray arr)
			{
				jsonArray = arr;
			}
			if (jsonArray != null)
			{
				foreach (JsonNode? item in jsonArray)
				{
					if (!(item is JsonObject jObject))
					{
						continue;
					}
					Dictionary<string, object> expressionDict = new Dictionary<string, object>();
					foreach (KeyValuePair<string, JsonNode?> prop in jObject)
					{
						expressionDict[prop.Key] = prop.Value?.ToString()!;
					}
					expressionList.Add(expressionDict);
				}
			}
			else if (expressionsArgument is IEnumerable enumerable)
			{
				foreach (object item2 in enumerable)
				{
					if (item2 is Dictionary<string, object> dict)
					{
						expressionList.Add(dict);
					}
				}
			}
			for (int i = 0; i < expressionList.Count; i++)
			{
				Dictionary<string, object> expression = expressionList[i];
				if (!expression.ContainsKey("category") || !expression.ContainsKey("property") || !expression.ContainsKey("operator") || !expression.ContainsKey("value"))
				{
					List<string> missingKeys = new List<string>();
					if (!expression.ContainsKey("category"))
					{
						missingKeys.Add("category");
					}
					if (!expression.ContainsKey("property"))
					{
						missingKeys.Add("property");
					}
					if (!expression.ContainsKey("operator"))
					{
						missingKeys.Add("operator");
					}
					if (!expression.ContainsKey("value"))
					{
						missingKeys.Add("value");
					}
					string errorMessage = string.Format("Invalid filter expression at index {0}: missing required keys: {1}", i, string.Join(", ", missingKeys));
					throw new FilterExpressionException(errorMessage);
				}
				string category = expression["category"].ToString()!;
				string property = expression["property"].ToString()!;
				string operatorStr = expression["operator"].ToString()!;
				string value = expression["value"].ToString()!;
				// Tekla applies an item's operator between that item and the NEXT one.
				BinaryFilterOperatorType logicalOp = BinaryFilterOperatorType.BOOLEAN_AND;
				if (i < expressionList.Count - 1
					&& expression.TryGetValue("logicalOperator", out var logicalOpValue)
					&& string.Equals(logicalOpValue?.ToString(), "OR", StringComparison.OrdinalIgnoreCase))
				{
					logicalOp = BinaryFilterOperatorType.BOOLEAN_OR;
				}
				BinaryFilterExpression filterExpression = CreateFilterExpression(category, property, operatorStr, value);
				if (filterExpression == null)
				{
					string errorMessage2 = $"Failed to create filter expression for category '{category}', property '{property}', operator '{operatorStr}', value '{value}' at index {i}";
					throw new FilterExpressionException(errorMessage2, category, property, operatorStr, value);
				}
				expressions.Add(new BinaryFilterExpressionItem(filterExpression, logicalOp));
			}
			return expressions;
		}

		private static BinaryFilterExpression CreateFilterExpression(string category, string property, string operatorStr, string value)
		{
			try
			{
				if (category == "Template")
				{
					if (!IsStringOnlyOperator(operatorStr) && double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedValue))
					{
						TemplateFilterExpressions.CustomNumber typeExpr = new TemplateFilterExpressions.CustomNumber(property);
						NumericConstantFilterExpression numValue = new NumericConstantFilterExpression(parsedValue);
						NumericOperatorType numOp = GetNumericOperator(operatorStr);
						return new BinaryFilterExpression(typeExpr, numOp, numValue);
					}
					return CreateStringExpression(new TemplateFilterExpressions.CustomString(property), operatorStr, value);
				}
				switch (category)
				{
				case "Object":
					return CreateObjectFilterExpression(property, operatorStr, value);
				case "Part":
					return CreatePartFilterExpression(property, operatorStr, value);
				case "Assembly":
					return CreateAssemblyFilterExpression(property, operatorStr, value);
				case "Component":
					return CreateComponentFilterExpression(property, operatorStr, value);
				case "Bolt":
					return CreateBoltFilterExpression(property, operatorStr, value);
				case "ReinforcingBar":
					return CreateReinforcingBarFilterExpression(property, operatorStr, value);
				case "ReferenceObject":
					return CreateReferenceObjectFilterExpression(property, operatorStr, value);
				case "Surface":
					return CreateSurfaceFilterExpression(property, operatorStr, value);
				case "PourObject":
					return CreatePourObjectFilterExpression(property, operatorStr, value);
				case "PourUnit":
					return CreatePourUnitFilterExpression(property, operatorStr, value);
				case "ConstructionObject":
					return CreateConstructionObjectFilterExpression(property, operatorStr, value);
				case "Load":
					return CreateLoadFilterExpression(property, operatorStr, value);
				case "Weld":
					return CreateWeldFilterExpression(property, operatorStr, value);
				case "Location breakdown structure":
					return CreateLocationBreakdownStructureFilterExpression(property, operatorStr, value);
				default:
				{
					string errorMessage = "Unsupported filter category: '" + category + "'. Supported categories are: Object, Part, Assembly, Component, Bolt, ReinforcingBar, ReferenceObject, Surface, PourObject, PourUnit, ConstructionObject, Load, Weld, Location breakdown structure, Template";
					throw new FilterExpressionException(errorMessage, category, property, operatorStr, value);
				}
				}
			}
			catch (FilterExpressionException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				string errorMessage2 = "Error creating filter expression for category '" + category + "', property '" + property + "', operator '" + operatorStr + "', value '" + value + "': " + ex2.Message;
				throw new FilterExpressionException(errorMessage2, ex2, category, property, operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateObjectFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "object type":
			case "type":
				return CreateObjectTypeExpression(new ObjectFilterExpressions.Type(), operatorStr, value);
			case "guid":
				return CreateStringExpression(new ObjectFilterExpressions.Guid(), operatorStr, value);
			case "idnumber":
			case "id number":
				return CreateNumericExpression(new ObjectFilterExpressions.IdNumber(), "Object", property, operatorStr, value);
			case "iscomponent":
			case "is component":
				return CreateNumericExpression(new ObjectFilterExpressions.IsComponent(), "Object", property, operatorStr, value);
			case "phase":
				return CreateNumericExpression(new ObjectFilterExpressions.Phase(), "Object", property, operatorStr, value);
			default:
				return CreateStringExpression(new ObjectFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreatePartFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
				return CreateStringExpression(new PartFilterExpressions.Name(), operatorStr, value);
			case "class":
				return CreateNumericExpression(new PartFilterExpressions.Class(), "Part", property, operatorStr, value);
			case "profile":
				return CreateStringExpression(new PartFilterExpressions.Profile(), operatorStr, value);
			case "material":
				return CreateStringExpression(new PartFilterExpressions.Material(), operatorStr, value);
			case "finish":
				return CreateStringExpression(new PartFilterExpressions.Finish(), operatorStr, value);
			case "lot":
				return CreateNumericExpression(new PartFilterExpressions.Lot(), "Part", property, operatorStr, value);
			case "numberingseries":
			case "numbering series":
				return CreateStringExpression(new PartFilterExpressions.NumberingSeries(), operatorStr, value);
			case "phase":
				return CreateNumericExpression(new PartFilterExpressions.Phase(), "Part", property, operatorStr, value);
			case "positionnumber":
			case "position number":
				return CreateStringExpression(new PartFilterExpressions.PositionNumber(), operatorStr, value);
			case "prefix":
				return CreateStringExpression(new PartFilterExpressions.Prefix(), operatorStr, value);
			case "primarypart":
			case "primary part":
				return CreateStringExpression(new PartFilterExpressions.PrimaryPart(), operatorStr, value);
			case "startnumber":
			case "start number":
				return CreateNumericExpression(new PartFilterExpressions.StartNumber(), "Part", property, operatorStr, value);
			case "pourphase":
			case "pour phase":
				return CreateNumericExpression(new PartFilterExpressions.PourPhase(), "Part", property, operatorStr, value);
			default:
				return CreateStringExpression(new PartFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateAssemblyFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
				return CreateStringExpression(new AssemblyFilterExpressions.Name(), operatorStr, value);
			case "type":
				return CreateStringExpression(new AssemblyFilterExpressions.Type(), operatorStr, value);
			case "mainpartname":
			case "main part name":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("MAINPART.NAME"), operatorStr, value);
			case "idnumber":
			case "id number":
				return CreateStringExpression(new AssemblyFilterExpressions.IdNumber(), operatorStr, value);
			case "guid":
				return CreateStringExpression(new AssemblyFilterExpressions.Guid(), operatorStr, value);
			case "level":
				return CreateStringExpression(new AssemblyFilterExpressions.Level(), operatorStr, value);
			case "phase":
				return CreateStringExpression(new AssemblyFilterExpressions.Phase(), operatorStr, value);
			case "positionnumber":
			case "position number":
				return CreateStringExpression(new AssemblyFilterExpressions.PositionNumber(), operatorStr, value);
			case "prefix":
				return CreateStringExpression(new AssemblyFilterExpressions.Prefix(), operatorStr, value);
			case "series":
				return CreateStringExpression(new AssemblyFilterExpressions.Series(), operatorStr, value);
			case "startnumber":
			case "start number":
				return CreateStringExpression(new AssemblyFilterExpressions.StartNumber(), operatorStr, value);
			default:
				return CreateStringExpression(new AssemblyFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateComponentFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
				return CreateStringExpression(new ComponentFilterExpressions.Name(), operatorStr, value);
			case "connectioncode":
			case "connection code":
				return CreateStringExpression(new ComponentFilterExpressions.ConnectionCode(), operatorStr, value);
			case "phase":
				return CreateNumericExpression(new ComponentFilterExpressions.Phase(), "Component", property, operatorStr, value);
			case "runningnumber":
			case "running number":
				return CreateStringExpression(new ComponentFilterExpressions.RunningNumber(), operatorStr, value);
			case "isconceptual":
			case "is conceptual":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("IS_CONCEPTUAL"), operatorStr, value);
			default:
				return CreateStringExpression(new ComponentFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateBoltFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
			{
				string nameErrorMessage = "Property 'Name' is not supported for Bolt category. Supported properties are: 'Hole1Type', 'Hole2Type', 'Hole3Type', 'Hole4Type', 'Hole5Type'";
				throw new FilterExpressionException(nameErrorMessage, "Bolt", property, operatorStr, value);
			}
			case "hole1type":
			case "hole 1 type":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("HOLE_1_TYPE"), operatorStr, value);
			case "hole2type":
			case "hole 2 type":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("HOLE_2_TYPE"), operatorStr, value);
			case "hole3type":
			case "hole 3 type":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("HOLE_3_TYPE"), operatorStr, value);
			case "hole4type":
			case "hole 4 type":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("HOLE_4_TYPE"), operatorStr, value);
			case "hole5type":
			case "hole 5 type":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("HOLE_5_TYPE"), operatorStr, value);
			default:
			{
				string boltErrorMessage = "Unsupported property '" + property + "' for Bolt category. Supported properties are: 'Hole1Type', 'Hole2Type', 'Hole3Type', 'Hole4Type', 'Hole5Type'";
				throw new FilterExpressionException(boltErrorMessage, "Bolt", property, operatorStr, value);
			}
			}
		}

		private static BinaryFilterExpression CreateReinforcingBarFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.Name(), operatorStr, value);
			case "class":
				return CreateNumericExpression(new ReinforcingBarFilterExpressions.Class(), "ReinforcingBar", property, operatorStr, value);
			case "diameter":
				return CreateNumericExpression(new ReinforcingBarFilterExpressions.Diameter(), "ReinforcingBar", property, operatorStr, value);
			case "jointype":
			case "join type":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.JoinType(), operatorStr, value);
			case "length":
				return CreateNumericExpression(new ReinforcingBarFilterExpressions.Length(), "ReinforcingBar", property, operatorStr, value);
			case "material":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.Material(), operatorStr, value);
			case "numberingseries":
			case "numbering series":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.NumberingSeries(), operatorStr, value);
			case "phase":
				return CreateNumericExpression(new ReinforcingBarFilterExpressions.Phase(), "ReinforcingBar", property, operatorStr, value);
			case "position":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.Position(), operatorStr, value);
			case "positionnumber":
			case "position number":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.PositionNumber(), operatorStr, value);
			case "prefix":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.Prefix(), operatorStr, value);
			case "shape":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.Shape(), operatorStr, value);
			case "size":
				return CreateStringExpression(new ReinforcingBarFilterExpressions.Size(), operatorStr, value);
			case "startnumber":
			case "start number":
				return CreateNumericExpression(new ReinforcingBarFilterExpressions.StartNumber(), "ReinforcingBar", property, operatorStr, value);
			default:
				return CreateStringExpression(new ReinforcingBarFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateSurfaceFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
				return CreateStringExpression(new SurfaceFilterExpressions.Name(), operatorStr, value);
			case "type":
				return CreateStringExpression(new SurfaceFilterExpressions.Type(), operatorStr, value);
			default:
				return CreateStringExpression(new SurfaceFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateReferenceObjectFilterExpression(string property, string operatorStr, string value)
		{
			return CreateStringExpression(new ReferenceObjectFilterExpressions.CustomString(property), operatorStr, value);
		}

		private static BinaryFilterExpression CreatePourObjectFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "pournumber":
			case "pour number":
				return CreateStringExpression(new PourObjectFilterExpressions.PourNumber(), operatorStr, value);
			case "pourtype":
			case "pour type":
				return CreateStringExpression(new PourObjectFilterExpressions.PourType(), operatorStr, value);
			case "concretemixture":
			case "concrete mixture":
				return CreateStringExpression(new PourObjectFilterExpressions.ConcreteMixture(), operatorStr, value);
			case "material":
				return CreateStringExpression(new PourObjectFilterExpressions.Material(), operatorStr, value);
			case "pourphase":
			case "pour phase":
				return CreateStringExpression(new PourObjectFilterExpressions.PourPhase(), operatorStr, value);
			default:
				return CreateStringExpression(new PourObjectFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreatePourUnitFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "name":
				return CreateStringExpression(new PourUnitFilterExpressions.Name(), operatorStr, value);
			case "guid":
				return CreateStringExpression(new PourUnitFilterExpressions.Guid(), operatorStr, value);
			case "assignmenttype":
			case "assignment type":
				return CreateStringExpression(new TemplateFilterExpressions.CustomString("ADDED_TO_POUR_UNIT"), operatorStr, value);
			default:
				return CreateStringExpression(new PourUnitFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateConstructionObjectFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "phase":
				return CreateNumericExpression(new ConstructionObjectFilterExpressions.Phase(), "ConstructionObject", property, operatorStr, value);
			case "type":
				return CreateObjectTypeExpression(new ConstructionObjectFilterExpressions.Type(), operatorStr, value);
			default:
				return CreateStringExpression(new ConstructionObjectFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateLoadFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "group":
				return CreateStringExpression(new LoadFilterExpressions.Group(), operatorStr, value);
			case "phase":
				return CreateNumericExpression(new LoadFilterExpressions.Phase(), "Load", property, operatorStr, value);
			case "type":
				return CreateStringExpression(new LoadFilterExpressions.Type(), operatorStr, value);
			default:
				return CreateStringExpression(new LoadFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateWeldFilterExpression(string property, string operatorStr, string value)
		{
			switch (property.ToLowerInvariant())
			{
			case "phase":
				return CreateNumericExpression(new WeldFilterExpressions.Phase(), "Weld", property, operatorStr, value);
			case "positionnumber":
			case "position number":
				return CreateStringExpression(new WeldFilterExpressions.PositionNumber(), operatorStr, value);
			case "referencetext":
			case "reference text":
				return CreateStringExpression(new WeldFilterExpressions.ReferenceText(), operatorStr, value);
			case "sizeaboveline":
			case "size above line":
				return CreateNumericExpression(new WeldFilterExpressions.SizeAboveLine(), "Weld", property, operatorStr, value);
			case "sizebelowline":
			case "size below line":
				return CreateNumericExpression(new WeldFilterExpressions.SizeBelowLine(), "Weld", property, operatorStr, value);
			case "typeaboveline":
			case "type above line":
				return CreateNumericExpression(new WeldFilterExpressions.TypeAboveLine(), "Weld", property, operatorStr, value);
			case "typebelowline":
			case "type below line":
				return CreateNumericExpression(new WeldFilterExpressions.TypeBelowLine(), "Weld", property, operatorStr, value);
			case "weldingsite":
			case "welding site":
				return CreateNumericExpression(new WeldFilterExpressions.WeldingSite(), "Weld", property, operatorStr, value);
			default:
				return CreateStringExpression(new WeldFilterExpressions.CustomString(property), operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateLocationBreakdownStructureFilterExpression(string property, string operatorStr, string value)
		{
			string quotedValue = "\"" + value + "\"";
			switch (property.ToLowerInvariant())
			{
			case "floor":
			case "storey":
			case "story":
				return CreateStringExpression(new LogicalAreaFilterExpressions.Story(), operatorStr, quotedValue);
			case "building":
				return CreateStringExpression(new LogicalAreaFilterExpressions.Building(), operatorStr, quotedValue);
			case "section":
				return CreateStringExpression(new LogicalAreaFilterExpressions.Section(), operatorStr, quotedValue);
			case "site":
				return CreateStringExpression(new LogicalAreaFilterExpressions.Site(), operatorStr, quotedValue);
			default:
				return CreateStringExpression(new LogicalAreaFilterExpressions.CustomString(property), operatorStr, quotedValue);
			}
		}

		private static BinaryFilterExpression CreateStringExpression(StringFilterExpression expression, string operatorStr, string value)
		{
			return new BinaryFilterExpression(expression, GetStringOperator(operatorStr), new StringConstantFilterExpression(value));
		}

		private static BinaryFilterExpression CreateNumericExpression(NumericFilterExpression expression, string category, string property, string operatorStr, string value)
		{
			try
			{
				return new BinaryFilterExpression(expression, GetNumericOperator(operatorStr), new NumericConstantFilterExpression(ParseNumber(value)));
			}
			catch (FormatException ex)
			{
				throw new FilterExpressionException($"Invalid numeric value '{value}' for {category}.{property} property", ex, category, property, operatorStr, value);
			}
		}

		private static BinaryFilterExpression CreateObjectTypeExpression(NumericFilterExpression expression, string operatorStr, string value)
		{
			return new BinaryFilterExpression(expression, GetNumericOperator(operatorStr), new NumericConstantFilterExpression(GetObjectTypeNumericValue(value)));
		}

		private static bool IsStringOnlyOperator(string operatorStr)
		{
			switch (operatorStr.ToUpperInvariant())
			{
			case "CONTAINS":
			case "NOT_CONTAINS":
			case "STARTS_WITH":
			case "NOT_STARTS_WITH":
			case "ENDS_WITH":
			case "NOT_ENDS_WITH":
				return true;
			default:
				return false;
			}
		}

		private static StringOperatorType GetStringOperator(string operatorStr)
		{
			switch (operatorStr.ToUpperInvariant())
			{
			case "IS_EQUAL":
				return StringOperatorType.IS_EQUAL;
			case "IS_NOT_EQUAL":
				return StringOperatorType.IS_NOT_EQUAL;
			case "CONTAINS":
				return StringOperatorType.CONTAINS;
			case "NOT_CONTAINS":
				return StringOperatorType.NOT_CONTAINS;
			case "STARTS_WITH":
				return StringOperatorType.STARTS_WITH;
			case "NOT_STARTS_WITH":
				return StringOperatorType.NOT_STARTS_WITH;
			case "ENDS_WITH":
				return StringOperatorType.ENDS_WITH;
			case "NOT_ENDS_WITH":
				return StringOperatorType.NOT_ENDS_WITH;
			default:
				throw new FilterExpressionException($"Unknown string operator '{operatorStr}'. Supported: IS_EQUAL, IS_NOT_EQUAL, CONTAINS, NOT_CONTAINS, STARTS_WITH, NOT_STARTS_WITH, ENDS_WITH, NOT_ENDS_WITH");
			}
		}

		private static NumericOperatorType GetNumericOperator(string operatorStr)
		{
			switch (operatorStr.ToUpperInvariant())
			{
			case "IS_EQUAL":
				return NumericOperatorType.IS_EQUAL;
			case "IS_NOT_EQUAL":
				return NumericOperatorType.IS_NOT_EQUAL;
			case "GREATER_THAN":
				return NumericOperatorType.GREATER_THAN;
			case "SMALLER_THAN":
				return NumericOperatorType.SMALLER_THAN;
			case "GREATER_OR_EQUAL":
				return NumericOperatorType.GREATER_OR_EQUAL;
			case "SMALLER_OR_EQUAL":
				return NumericOperatorType.SMALLER_OR_EQUAL;
			default:
				throw new FilterExpressionException($"Unknown numeric operator '{operatorStr}'. Supported: IS_EQUAL, IS_NOT_EQUAL, GREATER_THAN, SMALLER_THAN, GREATER_OR_EQUAL, SMALLER_OR_EQUAL");
			}
		}

		// Filter criteria come from MCP clients, so "30.5" must work on any Windows locale;
		// the local decimal separator is still accepted as a fallback.
		private static double ParseNumber(string value)
		{
			return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
				? number
				: double.Parse(value, NumberStyles.Float, CultureInfo.CurrentCulture);
		}

		private static double GetObjectTypeNumericValue(string value)
		{
			if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var numericValue))
			{
				return numericValue;
			}
			if (Enum.TryParse<TeklaStructuresDatabaseTypeEnum>(value, true, out var enumValue))
			{
				return (double)enumValue;
			}
			switch (value.ToUpperInvariant())
			{
			case "PART":
			case "BEAM":
			case "COLUMN":
			case "PLATE":
			case "STEEL":
			case "CONCRETE":
				return 2.0;
			case "REINFORCEMENT":
				return 47.0;
			case "WELD":
				return (double)TeklaStructuresDatabaseTypeEnum.WELDING;
			default:
				throw new FilterExpressionException($"Unknown object type '{value}'");
			}
		}
	}
}


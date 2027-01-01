using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    public class ValueParser
    {

        public static double? ConvertToDouble(string input, List<RegexPattern>? regexpatterns = null, CultureInfo? culture = null)
        {
            CultureInfo cultureInfo = culture ?? CultureInfo.InvariantCulture;
            if (string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            // Remove currency symbols and parentheses
            string cleanedInput = Regex.Replace(input, @"[^\d.,-]", "").Trim();

            if (regexpatterns != null && regexpatterns.Any())
            {
                foreach (var pattern in regexpatterns)
                {
                    bool isIgnoreCase = pattern.OptionIgnoreCase ?? false;
                    bool isRightToLeft = pattern.OptionRightToLeft ?? false;
                    RegexOptions options = isIgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;
                    options |= isRightToLeft ? RegexOptions.RightToLeft : RegexOptions.None;
                    string regexCleanedInput = Regex.Match(cleanedInput, pattern.Syntax, options).Value;
                    if (double.TryParse(regexCleanedInput, NumberStyles.Any, cultureInfo, out double numVal))
                    {
                        return numVal;
                    }
                }
            }

            // Handle European format
            //Temporarily commented out as it might cause confusion due to missing test case
            //Better to be dependent on CultureInfo
            //if (cleanedInput.Contains(",") && cleanedInput.LastIndexOf(",") > cleanedInput.LastIndexOf(".") && cleanedInput.LastIndexOf(".") != -1)
            //{
            //    cleanedInput = cleanedInput.Replace(".", "").Replace(",", ".");
            //}
            //else
            //{
            //    cleanedInput = cleanedInput.Replace(",", "");
            //}

            if (double.TryParse(cleanedInput, NumberStyles.Any, cultureInfo, out double result))
            {
                return result;
            }

            return null;
        }

        /// <summary>As <see cref="ConvertToDouble"/>, for processing. Null also for a number no invoice can hold.</summary>
        public static decimal? ConvertToDecimal(string input, CultureInfo? culture = null) =>
            Money.FromDouble(ConvertToDouble(input, null, culture));

        public static DateTime? ConvertToDatetime(string input, List<RegexPattern>? regexpatterns = null, CultureInfo? culture = null)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            if (DateTimeHelper.TryParseDateFromString(input, out DateTime result, culture))
            {
                return result;
            }

            return null;
        }

        public static string ConvertToPlaintextString(string input, List<RegexPattern>? regexpatterns = null, CultureInfo? culture = null)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return string.Empty;
            }
            string cleanedInput = input;

            if (regexpatterns != null && regexpatterns.Any())
            {
                foreach (var pattern in regexpatterns)
                {
                    bool isIgnoreCase = pattern.OptionIgnoreCase ?? false;
                    bool isRightToLeft = pattern.OptionRightToLeft ?? false;
                    RegexOptions options = isIgnoreCase ? RegexOptions.IgnoreCase : RegexOptions.None;
                    options |= isRightToLeft ? RegexOptions.RightToLeft : RegexOptions.None;
                    cleanedInput = Regex.Replace(input, pattern.Syntax, pattern.TextReplace ?? "", options);
                }
            }
            return cleanedInput;
        }

        public static Dictionary<string, string> ObjectToDictionary<T>(T obj)
        {
            var dictionary = new Dictionary<string, string>();
            try
            {
                if (obj is null)
                    return dictionary;

                // Use reflection to get all properties of the object
                foreach (PropertyInfo property in typeof(T).GetProperties())
                {
                    // Get the property name and value
                    string key = property.Name;
                    object? value = property.GetValue(obj);

                    // Add the key-value pair to the dictionary
                    dictionary[key] = value?.ToString() ?? "null";
                }
            }
            catch (Exception ex)
            {
                dictionary["Error"] = ex.Message;
            }
            return dictionary;
        }

        public static SortedDictionary<string, string> JsonToDictionary(string json, bool flattened = true, bool mergedArray = true)
        {
            var dict = new SortedDictionary<string, string>();
            using (var doc = JsonDocument.Parse(json))
            {
                if (flattened)
                {
                    FlattenJsonElement(doc.RootElement, dict, "", mergedArray);
                }
                else
                {
                    GetKeyValuePairs(doc, dict);
                }
            }
            return dict;
        }
        private static string GetStringValue(JsonElement element)
        {
            return element.ValueKind switch
            {
                JsonValueKind.String => element.GetString() ?? string.Empty,
                JsonValueKind.Number => element.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => element.ToString() ?? string.Empty,
            };
        }
        public static void GetKeyValuePairs(JsonDocument document, SortedDictionary<string, string> dict)
        {
            JsonElement root = document.RootElement;
            foreach (JsonProperty prop in root.EnumerateObject())
            {
                string val = GetStringValue(prop.Value);
                dict.Add(prop.Name, val);
            }
        }

        private static void FlattenJsonElement(JsonElement element, SortedDictionary<string, string> dict, string prefix, bool mergedArray)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var prop in element.EnumerateObject())
                    {
                        var newPrefix = string.IsNullOrEmpty(prefix) ? prop.Name : $"{prefix}.{prop.Name}";
                        FlattenJsonElement(prop.Value, dict, newPrefix, mergedArray);
                    }
                    break;

                case JsonValueKind.Array:
                    if (mergedArray)
                    {
                        var items = element.EnumerateArray()
                                           .Select(item => item.ToString())
                                           .ToArray();
                        dict[prefix] = string.Join(";", items);
                    }
                    else
                    {
                        int index = 0;
                        foreach (var item in element.EnumerateArray())
                        {
                            var arrayPrefix = $"{prefix}_[{index}]";
                            FlattenJsonElement(item, dict, arrayPrefix, mergedArray);
                            index++;
                        }
                    }
                    break;

                default:
                    dict[prefix] = element.ToString() ?? "null";
                    break;
            }
        }

        public static void AddNamesToList(string names, List<string> targetList)
        {
            foreach (var name in names.Split(new string[] { ",", ";" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var trimmedName = JsonElementHelper.NewLineAndSpaceToUnderscore(name);
                if (!targetList.Contains(trimmedName))
                {
                    targetList.Add(trimmedName);
                }
            }
        }
    }
}

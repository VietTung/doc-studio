using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DocumentExtraction.Domain.Shared.Helpers
{
    public static class JsonElementHelper
    {
        public static async Task<string> GetValueForResposnse(HttpResponseMessage response, string propertyKey)
        {
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            return GetValueFromJson(result, propertyKey);
        }
        public static string GetValueFromJson(JsonElement jsonElement, string propertyKey)
        {
            if (jsonElement.ValueKind != JsonValueKind.Undefined && jsonElement.TryGetProperty(propertyKey, out JsonElement element))
            {
                return element.ToString();
            }

            return string.Empty;
        }

        public static JsonElement? GetElementFromJson(JsonElement jsonElement, string propertyKey)
        {
            if (jsonElement.ValueKind != JsonValueKind.Undefined && jsonElement.TryGetProperty(propertyKey, out JsonElement element))
            {
                return element;
            }

            return null;
        }

        public static async Task<Guid> GetGuidForResponse(HttpResponseMessage response, string propertyKey)
        {
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (result.ValueKind != JsonValueKind.Undefined && result.TryGetProperty(propertyKey, out JsonElement element))
            {
                
                return element.ValueKind == JsonValueKind.Null ? Guid.Empty : new Guid(element.ToString());
            }

            return Guid.Empty;
        }

        public static async Task<int> GetIntForResponse(HttpResponseMessage response, string propertyKey)
        {
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            if (result.ValueKind != JsonValueKind.Undefined && result.TryGetProperty(propertyKey, out JsonElement element))
            {
                return Convert.ToInt32(element.ToString());
            }

            return 0;
        }

        public static string NewLineAndSpaceToUnderscore(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }
            string result = Regex.Replace(input, @"[\n\r ]+", "_").ToString();
            return result.ToLower().Trim();
        }
        
        public static bool IsJsonHasMultipleInvoice(string jsonString, string[] invoicesNames, out IList<string> invoiceJsons)
        {
            invoiceJsons = new List<string>();
            using (JsonDocument document = JsonDocument.Parse(jsonString))
            {
                JsonElement root = document.RootElement;
                foreach (JsonProperty prop in root.EnumerateObject())
                {
                    if (invoicesNames.Contains(NewLineAndSpaceToUnderscore(prop.Name)) && prop.Value.ValueKind == JsonValueKind.Array)
                    {
                        invoiceJsons = prop.Value.EnumerateArray().Select(x => x.ToString()).ToList();
                        return true;
                    }
                }
            }
            if (invoiceJsons.Count == 0)
            {
                invoiceJsons = new List<string>() { jsonString };
            }
            return invoiceJsons.Count > 1;
        }
    }
}

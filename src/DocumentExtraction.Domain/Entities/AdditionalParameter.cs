using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DocumentExtraction.Domain.Entities
{
    /// <summary>
    /// Shape of a single additional parameter. No longer read from the SQL <c>AdditionalParameter</c> table —
    /// instances are composed in-memory by <see cref="Reference.AdditionalParameterCatalog"/> from each logic
    /// class's <c>AcceptedParameter()</c>. Kept as the base of the API's <c>AdditionalParametersResponse</c>,
    /// which is the contract the web client's generated types alias.
    /// </summary>
    public class AdditionalParameter
    {
        public int Id { get; set; }
        public string ParameterName { get; set; } = null!;
        public string DataType { get; set; } = null!;
        public string? DefaultValue { get; set; }
        public string? Description { get; set; }
        public int? ParentId { get; set; }
        public bool IsActive { get; set; } 

    }
}

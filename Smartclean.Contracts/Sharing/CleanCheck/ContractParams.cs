using Smartclean.Contracts.Validation;
using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Sharing.CleanCheck
{
    public sealed class ContractParams
    {
        [Range(1, 10000)]
        public int PageNumber { get; set; } = 1;

        [Range(1, 50)]
        public int PageSize { get; set; } = 20;

        [StringLength(50)]
        [TextInput]
        public string? Search { get; set; }

        [EnumDataType(typeof(ContractStatus))]
        public ContractStatus? Status { get; set; }
    }
}
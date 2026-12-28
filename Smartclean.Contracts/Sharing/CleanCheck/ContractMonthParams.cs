using Smartclean.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Sharing.CleanCheck
{
    public sealed class ContractMonthParams
    {
        [Range(1, 10000)]
        public int PageNumber { get; set; } = 1;

        [Range(1, 50)]
        public int PageSize { get; set; } = 20;

        [EnumDataType(typeof(ContractMonthStatus))]
        public ContractMonthStatus? Status { get; set; }
    }
}
using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Sharing.CleanCheck
{
    public sealed class LocationCustomerParams
    {
        [Range(1, 10000)]
        public int PageNumber { get; set; } = 1;

        [Range(1, 50)]
        public int PageSize { get; set; } = 20;
    }
}

namespace Smartclean.Contracts.Sharing
{
    public class ProductParams
    {
        private const int MaxPageSize = 10;
        private const int MaxPageNumber = 10000;

        private int _pageSize = 3;
        private int _pageNumber = 1;

        public string? Sort { get; set; }
        public int? CategoryId { get; set; }
        public string? Search { get; set; }

        public int pageSize
        {
            get => _pageSize;
            set => _pageSize = Math.Clamp(
                value, 1, MaxPageSize);
        }

        public int PageNumber
        {
            get => _pageNumber;
            set => _pageNumber = Math.Clamp(
                value, 1, MaxPageNumber);
        }
    }
}

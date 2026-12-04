using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Smartclean.core.Sharing
{
    public class ProductParams
    {
        public string Sort { get; set; }
        public int? CategoryId { get; set; }

        public string Search { get; set; }
        public int MaxPageSize { get; set; } = 10;
        private int _pageSize = 3;

        public int pageSize
        {
            get { return _pageSize; }
            set { _pageSize = value < 1 ? 1 : Math.Min(value, MaxPageSize); }
        }
        public int PageNumber
        {
            get { return _pageNumber; }
            set { _pageNumber = value < 1 ? 1 : value; }
        }

        private int _pageNumber = 1;
    }
}

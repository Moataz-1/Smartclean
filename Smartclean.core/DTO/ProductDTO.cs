using Microsoft.AspNetCore.Http;
using Smartclean.core.Entities.Product;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;


namespace Smartclean.core.DTO
{
    public record ProductDTO
    {
        public int Id { get; set; }
        [Required]
        public string Name { get; set; }
        [Required]
        public string Description { get; set; }
        [Range(0, double.MaxValue)]
        public decimal NewPrice { get; set; }
        public decimal OldPrice { get; set; }
        public List<PhotoDTO> Photos { get; set; }
        public string CategoryName { get; set; }
    }
    public record PhotoDTO
    {
        public string ImageName { get; set; }
        public int ProductId { get; set; }
    }
    public record AddProductDTO
    {
        [Required]
        public string Name { get; set; }
        [Required]
        public string Description { get; set; }
        [Range(0, double.MaxValue)]
        public decimal NewPrice { get; set; }
        public decimal OldPrice { get; set; }
        [Range(1, int.MaxValue)]
        public int CategoryId { get; set; }
        public IFormFileCollection Photo { get; set; }
    }
    public record UpdateProductDTO : AddProductDTO
    {
        public int id { get; set; }
    }
}

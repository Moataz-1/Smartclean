namespace Smartclean.Domain.Entities
{
    public class BaseEntity<T> where T : struct
    {
        public T Id { get; set; }

    }

    public class BaseEntity : BaseEntity<int>
    {
    }
}


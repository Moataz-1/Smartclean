namespace Smartclean.Domain.Entities
{
    public class BaseEntity<T>
    {
        public T Id { get; set; }

    }

    public class BaseEntity : BaseEntity<int>
    {
    }
}


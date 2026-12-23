using System.ComponentModel.DataAnnotations;

namespace Smartclean.Contracts.Validation
{
    [AttributeUsage(
        AttributeTargets.Property |
        AttributeTargets.Parameter)]
    public sealed class TextInputAttribute : ValidationAttribute
    {
        public bool AllowMultiline { get; set; }

        public TextInputAttribute()
            : base("The {0} field contains unsupported characters.")
        {
        }

        public override bool IsValid(object? value)
        {
            if (value is null)
                return true;

            if (value is not string text)
                return false;

            foreach (var character in text)
            {
                if (!char.IsControl(character))
                    continue;

                if (AllowMultiline &&
                    character is '\r' or '\n' or '\t')
                {
                    continue;
                }

                return false;
            }

            return true;
        }
    }
}
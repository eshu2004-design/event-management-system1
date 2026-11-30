using System.ComponentModel.DataAnnotations;
using Ems.Application;
using Xunit;

namespace Ems.Application.Tests;

public class ProfileTests
{
    [Theory]
    [InlineData("Ada", "+1 202-555-0103", true)]
    [InlineData("", "5550103", false)]
    [InlineData("Ada", "invalid", false)]
    public void ProfileValidatesNameAndPhone(string name, string phone, bool expected)
    {
        var dto = new ProfileEdit(name, phone);
        Assert.Equal(
            expected,
            Validator.TryValidateObject(dto, new(dto), new List<ValidationResult>(), true)
        );
    }
}

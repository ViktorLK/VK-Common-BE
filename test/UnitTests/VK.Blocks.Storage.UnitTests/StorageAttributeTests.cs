using System.ComponentModel.DataAnnotations;
using VK.Blocks.Storage;

namespace VK.Blocks.Storage.UnitTests;

public sealed class StorageAttributeTests
{
    private sealed class ModelWithFileAttribute
    {
        [StorageFile(".jpg", ".png")]
        public string? FileName { get; set; }
    }

    private sealed class ModelWithPathAttribute
    {
        [StoragePath]
        public string? Path { get; set; }
    }

    [Fact]
    public void StorageFileAttribute_WhenValid_ValidationSucceeds()
    {
        // Arrange
        var model = new ModelWithFileAttribute { FileName = "picture.png" };
        var context = new ValidationContext(model);

        // Act
        var result = Validator.TryValidateObject(model, context, null, true);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void StorageFileAttribute_WhenInvalidExtension_ValidationFails()
    {
        // Arrange
        var model = new ModelWithFileAttribute { FileName = "document.pdf" };
        var context = new ValidationContext(model);

        // Act
        var result = Validator.TryValidateObject(model, context, null, true);

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public void StoragePathAttribute_WhenValid_ValidationSucceeds()
    {
        // Arrange
        var model = new ModelWithPathAttribute { Path = "documents/reports/q1" };
        var context = new ValidationContext(model);

        // Act
        var result = Validator.TryValidateObject(model, context, null, true);

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public void StoragePathAttribute_WhenContainsTraversal_ValidationFails()
    {
        // Arrange
        var model = new ModelWithPathAttribute { Path = "documents/../secret" };
        var context = new ValidationContext(model);

        // Act
        var result = Validator.TryValidateObject(model, context, null, true);

        // Assert
        result.Should().BeFalse();
    }
}

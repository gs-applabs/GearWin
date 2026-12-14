using GearWin.Migration;

namespace GearWin.Migration.Tests;

public sealed class FileTransferPolicyTests
{
    [Theory]
    [InlineData("CON.txt", false)]
    [InlineData("LPT1", false)]
    [InlineData("COM¹.log", false)]
    [InlineData("NUL", false)]
    [InlineData("a:b", false)]
    [InlineData("a.", false)]
    [InlineData("a ", false)]
    [InlineData("a/b", false)]
    [InlineData("..", false)]
    [InlineData("COM10.txt", true)]
    [InlineData("έγγραφο.txt", true)]
    [InlineData("notes.txt", true)]
    public void PortableNamesUseConservativeWindowsCompatiblePolicy(string name, bool expected)
        => Assert.Equal(expected, FileTransfer.IsPortableName(name));

    [Theory]
    [InlineData(4294967295L, "FAT32", true)]
    [InlineData(4294967296L, "fat32", false)]
    [InlineData(4294967296L, "exFAT", true)]
    [InlineData(4294967296L, "NTFS", true)]
    [InlineData(-1L, "NTFS", false)]
    public void FileSizeRespectsFat32Boundary(long bytes, string format, bool expected)
        => Assert.Equal(expected, FileTransfer.FitsDestinationFileSystem(bytes, format));

}

using System;
using System.IO;
using TiaGen.Core.IO;
using TiaGen.Core.Reporting;
using Xunit;

namespace TiaGen.Core.Tests
{
    public sealed class ProjectFilesTests : IDisposable
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 24, 10, 20, 30);

        private readonly TempDirectory _temp = new TempDirectory("tests");

        public void Dispose() => _temp.Dispose();

        [Fact]
        public void AtomicFile_Replaces_The_File_And_Leaves_No_Temporary_Files()
        {
            string file = Path.Combine(_temp.FullPath, "new", "report.json");

            AtomicFile.WriteAllText(file, "first");
            AtomicFile.WriteAllText(file, "zażółć");

            Assert.Equal("zażółć", File.ReadAllText(file));
            Assert.Single(Directory.GetFileSystemEntries(Path.GetDirectoryName(file)));
        }

        [Fact]
        public void Previous_Project_Is_Moved_Aside_And_Discarded_Only_On_Request()
        {
            string project = CreateFolder("Line", "Line.ap17");

            ExistingProjectFolder previous = ExistingProjectFolder.MoveAside(project + Path.DirectorySeparatorChar, Now);

            Assert.False(Directory.Exists(project));
            Assert.Equal(project + ".previous-20261224-102030", previous.MovedTo);
            Assert.True(File.Exists(Path.Combine(previous.MovedTo, "Line.ap17")));

            previous.Discard();
            Assert.False(Directory.Exists(previous.MovedTo));
        }

        [Fact]
        public void Folder_That_Is_Not_A_Tia_Project_Is_Never_Touched()
        {
            string documents = CreateFolder("Documents", "letter.txt");

            var error = Assert.Throws<ToolException>(() => ExistingProjectFolder.MoveAside(documents, Now));

            Assert.Equal("PROJECT_FOLDER_NOT_TIA", error.Code);
            Assert.True(File.Exists(Path.Combine(documents, "letter.txt")));
        }

        [Fact]
        public void Missing_And_Empty_Folders_Need_No_Copy()
        {
            string empty = Path.Combine(_temp.FullPath, "Empty");
            Directory.CreateDirectory(empty);

            Assert.Null(ExistingProjectFolder.MoveAside(empty, Now));
            Assert.Null(ExistingProjectFolder.MoveAside(Path.Combine(_temp.FullPath, "Missing"), Now));
        }

        [Fact]
        public void Interrupted_Project_Without_Ap_File_Is_Still_Recognized()
        {
            string project = CreateFolder("Broken", Path.Combine("System", "PEData.plf"));

            Assert.True(ExistingProjectFolder.LooksLikeTiaProject(project));
            Assert.False(ExistingProjectFolder.LooksLikeTiaProject(CreateFolder("Notes", "readme.apx")));
        }

        [Fact]
        public void TempDirectory_Is_Unique_And_Removed()
        {
            string first;
            using (var a = new TempDirectory("tests"))
            using (var b = new TempDirectory("tests"))
            {
                first = a.FullPath;
                Assert.NotEqual(a.FullPath, b.FullPath);
                Assert.True(File.Exists(a.WriteXml("FB_Motor", "<a/>")));
            }
            Assert.False(Directory.Exists(first));
        }

        private string CreateFolder(string name, string file)
        {
            string folder = Path.Combine(_temp.FullPath, name);
            string path = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "x");
            return folder;
        }
    }
}

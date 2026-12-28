// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace System.IO.Packaging.Tests
{
    public partial class Tests : FileCleanupTestBase
    {
        [Fact]
        public void Can_Create_Package_On_Unseekable_Stream()
        {
            var documentPath = "untitled.txt";
            Uri partUriDocument = PackUriHelper.CreatePartUri(new Uri(documentPath, UriKind.Relative));

            using (MemoryStream ms = new MemoryStream())
            using (WrappedStream ws = new WrappedStream(ms, true, true, false))
            {
                Package package = Package.Open(ws, FileMode.Create, FileAccess.Write);
                PackagePart part = package.CreatePart(partUriDocument, "application/text");

                package.Flush();
                package.Close();
                (package as IDisposable).Dispose();

                ms.Seek(0, SeekOrigin.Begin);

                package = Package.Open(ws, FileMode.Open, FileAccess.Read);

                Assert.NotNull(package.GetPart(partUriDocument));
            }
        }

        private static readonly DateTimeOffset s_entryTime = new(2001, 2, 3, 4, 5, 6, TimeSpan.FromHours(7));

        private static byte[] CreatePackage(FileAccess access, DateTimeOffset? entryTime)
        {
            MemoryStream ms = new();
            using (ZipPackage package = (ZipPackage)Package.Open(ms, FileMode.Create, access))
            {
                package.EntryLastWriteTime = entryTime;
                PackagePart part = AddPart(package, "/a.txt", "a");
                AddPart(package, "/dir/b.txt", "b");
                package.CreateRelationship(new Uri("/a.txt", UriKind.Relative), TargetMode.Internal, "http://a", "R1");
                part.CreateRelationship(new Uri("/dir/b.txt", UriKind.Relative), TargetMode.Internal, "http://b", "R1");
            }
            return ms.ToArray();
        }

        private static Dictionary<string, DateTime> GetEntryTimes(byte[] package)
        {
            using ZipArchive archive = new(new MemoryStream(package));
            return archive.Entries.ToDictionary(e => e.FullName, e => e.LastWriteTime.DateTime);
        }

        [Theory]
        [InlineData(FileAccess.Write)]
        [InlineData(FileAccess.ReadWrite)]
        public void EntryLastWriteTime_AppliesToAllEntries(FileAccess access)
        {
            Dictionary<string, DateTime> times = GetEntryTimes(CreatePackage(access, s_entryTime));

            Assert.Equal(
                ["[Content_Types].xml", "_rels/.rels", "_rels/a.txt.rels", "a.txt", "dir/b.txt"],
                times.Keys.Order(StringComparer.Ordinal));
            Assert.All(times.Values, time => Assert.Equal(s_entryTime.DateTime, time));
        }

        [Theory]
        [InlineData(FileAccess.Write)]
        [InlineData(FileAccess.ReadWrite)]
        public void EntryLastWriteTime_SameContentGivesSameBytes(FileAccess access)
        {
            byte[] first = CreatePackage(access, s_entryTime);

            Assert.Equal(first, CreatePackage(access, s_entryTime));
            Assert.NotEqual(first, CreatePackage(access, s_entryTime.AddSeconds(2)));
        }

        [Fact]
        public void EntryLastWriteTime_AppliesToCoreProperties()
        {
            MemoryStream ms = new();
            using (ZipPackage package = (ZipPackage)Package.Open(ms, FileMode.Create))
            {
                package.EntryLastWriteTime = s_entryTime;
                package.PackageProperties.Title = "title";
            }

            Dictionary<string, DateTime> times = GetEntryTimes(ms.ToArray());
            Assert.Contains(times.Keys, name => name.EndsWith(".psmdcp", StringComparison.Ordinal));
            Assert.All(times.Values, time => Assert.Equal(s_entryTime.DateTime, time));
        }

        [Fact]
        public void EntryLastWriteTime_NullUsesCurrentTime()
        {
            DateTime before = DateTime.Now.AddSeconds(-2); // the resolution of a zip entry
            Dictionary<string, DateTime> times = GetEntryTimes(CreatePackage(FileAccess.ReadWrite, entryTime: null));
            DateTime after = DateTime.Now;

            Assert.All(times.Values, time => Assert.InRange(time, before, after));
        }

        [Fact]
        public void EntryLastWriteTime_ExistingEntriesKeepTheirTime()
        {
            MemoryStream ms = new MemoryStream();
            ms.Write(CreatePackage(FileAccess.ReadWrite, s_entryTime));

            DateTimeOffset newTime = s_entryTime.AddYears(1);
            using (ZipPackage package = (ZipPackage)Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
            {
                Assert.Null(package.EntryLastWriteTime);
                package.EntryLastWriteTime = newTime;
                AddPart(package, "/c.xyz", "c");
            }

            Dictionary<string, DateTime> times = GetEntryTimes(ms.ToArray());
            Assert.Equal(s_entryTime.DateTime, times["a.txt"]);
            Assert.Equal(s_entryTime.DateTime, times["dir/b.txt"]);
            Assert.Equal(newTime.DateTime, times["c.xyz"]);
            Assert.Equal(newTime.DateTime, times["[Content_Types].xml"]); // created again for the new content type
        }

        [Fact]
        public void EntryLastWriteTime_AppliesToNewPieces()
        {
            MemoryStream ms = new();
            using (ZipArchive archive = new(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                AddEntry("[Content_Types].xml", """<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="bin" ContentType="application/octet-stream" /></Types>""");
                AddEntry("a.bin/[0].piece", "first");
                AddEntry("a.bin/[1].last.piece", "last");

                void AddEntry(string name, string content)
                {
                    using StreamWriter writer = new(archive.CreateEntry(name).Open());
                    writer.Write(content);
                }
            }

            using (ZipPackage package = (ZipPackage)Package.Open(ms, FileMode.Open, FileAccess.ReadWrite))
            {
                package.EntryLastWriteTime = s_entryTime;
                using Stream stream = package.GetPart(new Uri("/a.bin", UriKind.Relative)).GetStream(FileMode.Open, FileAccess.ReadWrite);
                stream.SetLength(0); // replaces the pieces with a new, empty one
            }

            Assert.Equal(s_entryTime.DateTime, GetEntryTimes(ms.ToArray())["a.bin/[0].last.piece"]);
        }

        [Theory]
        [InlineData(1979)]
        [InlineData(2108)]
        public void EntryLastWriteTime_OutOfRange_Throws(int year)
        {
            using ZipPackage package = (ZipPackage)Package.Open(new MemoryStream(), FileMode.Create);
            package.EntryLastWriteTime = s_entryTime;

            AssertExtensions.Throws<ArgumentOutOfRangeException>("value", () => package.EntryLastWriteTime = new DateTimeOffset(year, 6, 1, 0, 0, 0, TimeSpan.Zero));
            Assert.Equal(s_entryTime, package.EntryLastWriteTime);

            package.EntryLastWriteTime = null;
            Assert.Null(package.EntryLastWriteTime);
        }

        private static PackagePart AddPart(Package package, string path, string content)
        {
            PackagePart part = package.CreatePart(new Uri(path, UriKind.Relative), "text/plain", CompressionOption.Maximum);
            using Stream stream = part.GetStream(FileMode.Create, FileAccess.Write);
            stream.Write(Encoding.UTF8.GetBytes(content));
            return part;
        }
    }
}

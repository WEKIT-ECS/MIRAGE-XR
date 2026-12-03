using System;
using MirageXR;
using NUnit.Framework;

namespace Tests
{
    public class IdLibraryTests
    {
        private static IdLibrary CreateLibrary(params string[] ids)
        {
            var library = new IdLibrary(entry => entry);
            library.Load(ids, string.Empty);
            return library;
        }

        [Test]
        public void Load_NothingStoredAndEmptyDefault_IsEmptyAndNeedsSave()
        {
            var library = new IdLibrary(entry => entry);

            var changed = library.Load(null, string.Empty);

            Assert.IsTrue(changed);
            CollectionAssert.IsEmpty(library.Ids);
        }

        [Test]
        public void Load_NothingStored_StartsWithDefault()
        {
            var library = new IdLibrary(entry => entry);

            var changed = library.Load(null, "default");

            Assert.IsTrue(changed);
            CollectionAssert.AreEqual(new[] { "default" }, library.Ids);
        }

        [Test]
        public void Load_StoredEmptyEntries_AreDropped()
        {
            var library = new IdLibrary(entry => entry);

            var changed = library.Load(new[] { string.Empty, "a", " ", null, "b" }, string.Empty);

            Assert.IsTrue(changed);
            CollectionAssert.AreEqual(new[] { "a", "b" }, library.Ids);
        }

        [Test]
        public void Load_StoredDuplicates_KeepsFirstOccurrenceAndOrder()
        {
            var library = new IdLibrary(entry => entry);

            var changed = library.Load(new[] { "b", "a", "b" }, string.Empty);

            Assert.IsTrue(changed);
            CollectionAssert.AreEqual(new[] { "b", "a" }, library.Ids);
        }

        [Test]
        public void Load_CleanList_IsUnchanged()
        {
            var library = new IdLibrary(entry => entry);

            var changed = library.Load(new[] { "a", "b" }, "default");

            Assert.IsFalse(changed);
            CollectionAssert.AreEqual(new[] { "a", "b" }, library.Ids);
        }

        [Test]
        public void Load_EntriesWithTheSameId_AreMerged()
        {
            var library = new IdLibrary(entry => entry?.Replace("url:", string.Empty));

            var changed = library.Load(new[] { "url:a", "a" }, string.Empty);

            Assert.IsTrue(changed);
            CollectionAssert.AreEqual(new[] { "a" }, library.Ids);
        }

        [Test]
        public void Load_OwnList_KeepsContent()
        {
            var library = CreateLibrary("a", "b");

            var changed = library.Load(library.Ids, string.Empty);

            Assert.IsFalse(changed);
            CollectionAssert.AreEqual(new[] { "a", "b" }, library.Ids);
        }

        [TestCase("")]
        [TestCase(" ")]
        [TestCase(null)]
        public void Add_EmptyId_IsIgnored(string id)
        {
            var library = CreateLibrary("a");

            var added = library.Add(id);

            Assert.IsFalse(added);
            CollectionAssert.AreEqual(new[] { "a" }, library.Ids);
        }

        [Test]
        public void Add_ExistingId_MovesItToTheFront()
        {
            var library = CreateLibrary("a", "x");

            var added = library.Add("x");

            Assert.IsTrue(added);
            CollectionAssert.AreEqual(new[] { "x", "a" }, library.Ids);
        }

        [Test]
        public void Remove_ExistingId_RemovesIt()
        {
            var library = CreateLibrary("a", "b");

            var removed = library.Remove("a");

            Assert.IsTrue(removed);
            CollectionAssert.AreEqual(new[] { "b" }, library.Ids);
        }

        [Test]
        public void RemoveAndContains_EmptyId_ReturnFalse()
        {
            var library = CreateLibrary("a");

            Assert.IsFalse(library.Remove(string.Empty));
            Assert.IsFalse(library.Contains(string.Empty));
        }

        [Test]
        public void Ids_AfterChanges_IsTheSameInstance()
        {
            var library = new IdLibrary(entry => entry);
            var ids = library.Ids;

            library.Load(new[] { "a" }, string.Empty);
            library.Add("b");
            library.Remove("a");

            Assert.AreSame(ids, library.Ids);
            CollectionAssert.AreEqual(new[] { "b" }, ids);
        }

        [Test]
        public void Constructor_WithoutIdConversion_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => new IdLibrary(null));
        }
    }
}

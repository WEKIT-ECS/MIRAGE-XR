using System;
using System.Collections.Generic;
using System.Linq;

namespace MirageXR
{
    /// <summary>
    /// Ordered list of unique, non-empty content IDs, most recently used first.
    /// </summary>
    public class IdLibrary
    {
        private readonly Func<string, string> _getId;

        /// <summary>
        /// The IDs in the library. The list instance never changes, so it is safe to keep a reference to it.
        /// </summary>
        public List<string> Ids { get; } = new List<string>();

        /// <param name="getId">converts an entry (e.g. a full URL) to its ID</param>
        public IdLibrary(Func<string, string> getId)
        {
            _getId = getId ?? throw new ArgumentNullException(nameof(getId));
        }

        /// <summary>
        /// Replaces the content of the library, dropping empty and duplicate entries.
        /// </summary>
        /// <param name="stored">the saved entries, or null if nothing has been saved yet</param>
        /// <param name="defaultId">the initial entry if nothing has been saved yet, may be empty</param>
        /// <returns>true if the library differs from the saved entries and should be saved</returns>
        public bool Load(IEnumerable<string> stored, string defaultId)
        {
            var input = stored?.ToList();
            var entries = input ?? new List<string> { defaultId };
            var ids = entries.Select(_getId).Where(IsValid).Distinct().ToList();

            Ids.Clear();
            Ids.AddRange(ids);

            return input == null || !input.SequenceEqual(ids);
        }

        /// <summary>
        /// Puts the entry at the front of the library.
        /// </summary>
        /// <returns>false if the entry has no ID and was ignored</returns>
        public bool Add(string entry)
        {
            var id = _getId(entry);
            if (!IsValid(id))
            {
                return false;
            }

            Ids.Remove(id);
            Ids.Insert(0, id);
            return true;
        }

        /// <returns>true if the entry was in the library and has been removed</returns>
        public bool Remove(string entry)
        {
            var id = _getId(entry);
            return IsValid(id) && Ids.Remove(id);
        }

        public bool Contains(string entry)
        {
            var id = _getId(entry);
            return IsValid(id) && Ids.Contains(id);
        }

        private static bool IsValid(string id)
        {
            return !string.IsNullOrWhiteSpace(id);
        }
    }
}

using NUnit.Framework;
using UnityEngine;

namespace RoomOrchestra.Tests
{
    /// <summary>v6.2 for the other developers: story progress saved by an earlier build is cleared once, so Story starts
    /// from scratch with no cards; progress made after that is kept.</summary>
    public class StoryProgressTests
    {
        string UduKey => StoryLore.RestoredKey(InstrumentType.Udu);
        int m_SavedVersion, m_SavedUdu;

        [SetUp]
        public void Save()
        {
            m_SavedVersion = PlayerPrefs.GetInt(StoryDirector.ProgressVersionPref, -1);
            m_SavedUdu = PlayerPrefs.GetInt(UduKey, -1);
        }

        [TearDown]
        public void Restore()
        {
            if (m_SavedVersion < 0) PlayerPrefs.DeleteKey(StoryDirector.ProgressVersionPref); else PlayerPrefs.SetInt(StoryDirector.ProgressVersionPref, m_SavedVersion);
            if (m_SavedUdu < 0) PlayerPrefs.DeleteKey(UduKey); else PlayerPrefs.SetInt(UduKey, m_SavedUdu);
        }

        [Test]
        public void AnOlderSaveIsClearedOnceAndNewProgressIsKept()
        {
            PlayerPrefs.DeleteKey(StoryDirector.ProgressVersionPref);
            PlayerPrefs.SetInt(UduKey, 1); // the Udu restored in an earlier version
            Assert.IsTrue(StoryDirector.ResetOldProgress());
            Assert.AreEqual(0, PlayerPrefs.GetInt(UduKey, 0), "no cards: Story starts from scratch");
            PlayerPrefs.SetInt(UduKey, 1); // restored again in this version
            Assert.IsFalse(StoryDirector.ResetOldProgress());
            Assert.AreEqual(1, PlayerPrefs.GetInt(UduKey, 0), "kept from then on");
        }
    }
}

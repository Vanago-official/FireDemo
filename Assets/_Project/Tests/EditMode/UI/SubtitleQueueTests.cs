using FireDemo.UI;
using NUnit.Framework;

namespace FireDemo.Tests.UI
{
    public class SubtitleQueueTests
    {
        [Test]
        public void ShowsLinesInOrder()
        {
            var q = new SubtitleQueue();
            q.Enqueue("Рація", "Перша", 2f);
            q.Enqueue("Рація", "Друга", 2f);
            Assert.AreEqual("Рація: Перша", q.Current.Value.Formatted);
            // Друга чекає — першу скорочено до 60%.
            Assert.IsFalse(q.Tick(1.1f));
            Assert.IsTrue(q.Tick(0.2f));
            Assert.AreEqual("Друга", q.Current.Value.Text);
            Assert.IsTrue(q.Tick(2f));
            Assert.IsNull(q.Current);
        }

        [Test]
        public void DropsOldestWhenQueueFull()
        {
            var q = new SubtitleQueue(2);
            q.Enqueue("", "0", 1f);
            q.Enqueue("", "1", 1f);
            q.Enqueue("", "2", 1f);
            q.Enqueue("", "3", 1f);
            q.Tick(1f);
            Assert.AreEqual("2", q.Current.Value.Text);
            Assert.AreEqual("2", q.Current.Value.Formatted);
        }

        [Test]
        public void SameLineExtendsInsteadOfQueue()
        {
            var q = new SubtitleQueue();
            q.Enqueue("NPC", "Ай!", 1f);
            q.Tick(0.8f);
            q.Enqueue("NPC", "Ай!", 1f);
            Assert.IsFalse(q.Tick(0.8f));
            Assert.IsTrue(q.Tick(0.3f));
            Assert.IsNull(q.Current);
        }

        [Test]
        public void IgnoresEmptyText()
        {
            var q = new SubtitleQueue();
            q.Enqueue("A", "", 1f);
            Assert.IsNull(q.Current);
        }
    }
}

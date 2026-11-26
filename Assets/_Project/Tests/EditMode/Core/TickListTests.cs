using System.Collections.Generic;
using FireDemo.Core;
using NUnit.Framework;

namespace FireDemo.Tests.Core
{
    public class TickListTests
    {
        sealed class Item { public int Ticks; }

        static List<Item> Run(TickList<Item> list, System.Action<Item> extra = null)
        {
            var seen = new List<Item>();
            list.ForEach(i => { i.Ticks++; seen.Add(i); extra?.Invoke(i); }, null);
            return seen;
        }

        [Test]
        public void AddTwice_TicksOnce()
        {
            var list = new TickList<Item>();
            var a = new Item();
            list.Add(a);
            list.Add(a);
            Run(list);
            Assert.AreEqual(1, a.Ticks);
            Assert.AreEqual(1, list.Count);
        }

        [Test]
        public void Remove_StopsTicking_AndKeepsOthers()
        {
            var list = new TickList<Item>();
            var a = new Item(); var b = new Item(); var c = new Item();
            list.Add(a); list.Add(b); list.Add(c);
            list.Remove(a);
            list.Remove(new Item());
            CollectionAssert.AreEquivalent(new[] { b, c }, Run(list));
        }

        [Test]
        public void RemoveDuringIteration_SkipsRemoved_ThenCompacts()
        {
            var list = new TickList<Item>();
            var a = new Item(); var b = new Item(); var c = new Item();
            list.Add(a); list.Add(b); list.Add(c);
            // a знімає c посеред обходу, b знімає сам себе.
            var seen = Run(list, i => { if (i == a) list.Remove(c); if (i == b) list.Remove(b); });
            CollectionAssert.AreEqual(new[] { a, b }, seen);
            CollectionAssert.AreEqual(new[] { a }, Run(list));
            Assert.AreEqual(1, list.Count);
        }

        [Test]
        public void AddDuringIteration_TicksFromNextPass()
        {
            var list = new TickList<Item>();
            var a = new Item(); var b = new Item();
            list.Add(a);
            CollectionAssert.AreEqual(new[] { a }, Run(list, i => list.Add(b)));
            CollectionAssert.AreEquivalent(new[] { a, b }, Run(list));
        }

        [Test]
        public void ReAddAfterRemoveDuringIteration_Works()
        {
            var list = new TickList<Item>();
            var a = new Item();
            list.Add(a);
            Run(list, i => { list.Remove(a); list.Add(a); });
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual(1, Run(list).Count);
        }

        [Test]
        public void Exception_DoesNotStopOthers()
        {
            var list = new TickList<Item>();
            var a = new Item(); var b = new Item();
            list.Add(a); list.Add(b);
            int errors = 0;
            list.ForEach(i => { i.Ticks++; if (i == a) throw new System.Exception("boom"); }, e => errors++);
            Assert.AreEqual(1, errors);
            Assert.AreEqual(1, b.Ticks);
        }
    }
}

using FireDemo.Cheats;
using NUnit.Framework;

namespace FireDemo.Tests.EditMode.Cheats
{
    public sealed class CheatCodesTests
    {
        static bool Type(CheatCodes codes, string text, out CheatId id)
        {
            id = default;
            bool hit = false;
            foreach (char c in text)
                if (codes.Push(c, out var found))
                {
                    hit = true;
                    id = found;
                }
            return hit;
        }

        [Test]
        public void EachCode_Triggers_ItsCheat()
        {
            foreach (var (code, cheat) in CheatCodes.All)
            {
                Assert.IsTrue(Type(new CheatCodes(), code, out var id), code);
                Assert.AreEqual(cheat, id, code);
            }
        }

        [Test]
        public void CaseInsensitive_AndAfterNoise()
        {
            Assert.IsTrue(Type(new CheatCodes(), "wwwasd hesoYam", out var id));
            Assert.AreEqual(CheatId.Hesoyam, id);
        }

        [Test]
        public void Partial_OrWrong_DoesNotTrigger()
        {
            Assert.IsFalse(Type(new CheatCodes(), "HESOYA", out _));
            Assert.IsFalse(Type(new CheatCodes(), "AEZAKMX", out _));
        }

        [Test]
        public void TriggersOncePerTyping_BufferCleared()
        {
            var codes = new CheatCodes();
            Assert.IsTrue(Type(codes, "AEZAKMI", out _));
            Assert.IsFalse(Type(codes, "I", out _), "після спрацювання буфер чистий — хвіст коду не спрацьовує знову");
            Assert.IsTrue(Type(codes, "AEZAKMI", out _), "повторний набір — перемикає знову");
        }

        [Test]
        public void Clear_DropsPartialCode()
        {
            var codes = new CheatCodes();
            Type(codes, "DVERI", out _);
            codes.Clear();
            Assert.IsFalse(Type(codes, "GEN", out _));
        }
    }
}

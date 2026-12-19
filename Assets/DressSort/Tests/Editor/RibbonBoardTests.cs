#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class RibbonBoardTests
    {
        [TestCase(0, 82, 48)]
        [TestCase(1, 104, 56)]
        [TestCase(2, 135, 65)]
        public void RibbonRoutesReadClearlyAndHaveNoDeadlock(int id, int count, int depth)
        {
            var board = RibbonPatterns.Create(id);
            Assert.AreEqual(count, board.Remaining);
            Assert.AreEqual(8, board.Strips.Select(p => p.Dye).Distinct().Count());
            var occupied = new Dictionary<Vector2, RibbonBoard.Strip>();
            foreach (var p in board.Strips)
            {
                Assert.AreSame(p, board.Pick(p.Head));
                foreach (var v in p.Points)
                {
                    Assert.Less(Mathf.Abs(v.x) + board.Step, 349);
                    Assert.Less(Mathf.Abs(v.y) + board.Step, 408);
                    occupied.Add(v, p);
                }
            }
            foreach (var cell in occupied)
                foreach (var dir in new[]{ Vector2.up, Vector2.right })
                    if (occupied.TryGetValue(cell.Key + dir * board.Step, out var next) && next != cell.Value)
                        Assert.AreNotEqual(cell.Value.Dye, next.Dye);

            Assert.IsFalse(board.Pull(board.Strips.First(p => board.Blocker(p, out _) != null)));
            Assert.AreEqual(count, board.Remaining);
            // Topological layers prove acyclicity. Removing any open strip can only free more exits.
            int layers = 0;
            while (board.Remaining > 0)
            {
                var open = board.Strips.Where(p => !p.Removed && board.Blocker(p, out _) == null).ToList();
                if (layers == 0) Assert.AreEqual(3, open.Count);
                Assert.IsNotEmpty(open);
                foreach (var p in open)
                {
                    Assert.IsTrue(board.Pull(p));
                    Assert.IsFalse(board.Pull(p));
                }
                layers++;
            }
            Assert.AreEqual(depth, layers);
            Assert.IsNull(board.FindExit());
        }
    }
}
#endif

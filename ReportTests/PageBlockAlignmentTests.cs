using System.Collections.Generic;
using System.Reflection;
using Majorsilence.Reporting.Rdl;
using NUnit.Framework;

namespace ReportTests
{
    /// <summary>
    /// A page keeps a layout block beside each item while horizontal paging is possible. Removing
    /// items or restoring a page snapshot must keep the two lists aligned.
    /// </summary>
    [TestFixture]
    public class PageBlockAlignmentTests
    {
        static readonly FieldInfo BlocksField =
            typeof(Page).GetField("_itemBlocks", BindingFlags.Instance | BindingFlags.NonPublic);

        static Page PageWithItems(params LayoutBlock[] blocks)
        {
            Page page = new Page(1);
            for (int i = 0; i < blocks.Length; i++)
                page.AddObject(new PageText("item") { X = i * 100 });
            BlocksField.SetValue(page, new List<LayoutBlock>(blocks));
            return page;
        }

        static LayoutBlock Block() => new LayoutBlock();

        [Test]
        public void RemoveContentsAfter_TruncatesTheBlocksWithTheItems()
        {
            LayoutBlock first = Block(), second = Block(), third = Block();
            Page page = PageWithItems(first, second, third);

            page.RemoveContentsAfter(new Page.Contents { Items = 1 });

            Assert.That(page.Count, Is.EqualTo(1));
            Assert.That(page.BlockAt(0), Is.SameAs(first));
            Assert.That(page.BlockAt(1), Is.Null);
        }

        [Test]
        public void RemoveItemsPast_RemovesTheBlocksOfTheItemsItTakesOff()
        {
            LayoutBlock first = Block(), second = Block(), third = Block();
            Page page = PageWithItems(first, second, third);

            page.RemoveItemsPast(50, 0);

            Assert.That(page.Count, Is.EqualTo(1));
            Assert.That(page.BlockAt(0), Is.SameAs(first));
            Assert.That(page.BlockAt(1), Is.Null);
        }

        [Test]
        public void RestoringAPageSnapshot_RestoresItsBlocks()
        {
            LayoutBlock first = Block(), second = Block(), third = Block();
            Page page = PageWithItems(first, second, third);
            Page.PageSnapshot snapshot = page.TakeSnapshot();

            page.RemoveObjectsFrom(1);
            page.Restore(snapshot);

            Assert.That(page.Count, Is.EqualTo(3));
            Assert.That(page.BlockAt(0), Is.SameAs(first));
            Assert.That(page.BlockAt(1), Is.SameAs(second));
            Assert.That(page.BlockAt(2), Is.SameAs(third));
        }
    }
}

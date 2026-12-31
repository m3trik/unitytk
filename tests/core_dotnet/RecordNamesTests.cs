using System.Collections.Generic;
using NUnit.Framework;

namespace M3trik.Unitytk.Core.Tests
{
    /// <summary>Which node a name a person wrote is (<see cref="RecordNames"/>), each clause of the rule.</summary>
    public class RecordNamesTests
    {
        sealed class Node
        {
            public Node(string name, Node parent = null)
            {
                Name = name;
                Parent = parent;
            }

            public string Name { get; }
            public Node Parent { get; }
        }

        static RecordNames.Match<Node> Find(IEnumerable<Node> nodes, params string[] path)
            => RecordNames.Find(nodes, path, n => n.Name, n => n.Parent);

        [Test]
        public void A_leaf_is_the_name_after_the_last_colon()
        {
            Assert.That(RecordNames.Leaf("a:b:elbow"), Is.EqualTo("elbow"));
            Assert.That(RecordNames.Leaf("elbow"), Is.EqualTo("elbow"));
            Assert.That(RecordNames.Leaf(null), Is.EqualTo(""));
        }

        [Test]
        public void A_name_is_the_exact_one_else_the_one_of_its_leaf_case_sensitive()
        {
            var nodes = new List<Node> { new Node("elbow"), new Node("ns:elbow"), new Node("ns:base") };
            Assert.That(Find(nodes, "elbow").Item, Is.SameAs(nodes[0]));
            Assert.That(Find(nodes, "ns:elbow").Item, Is.SameAs(nodes[1]));
            Assert.That(Find(nodes, "base").Item, Is.SameAs(nodes[2]), "by its leaf");
            Assert.That(Find(nodes, "Elbow").Outcome, Is.EqualTo(RecordNames.Outcome.Absent));
            Assert.That(Find(nodes, "").Outcome, Is.EqualTo(RecordNames.Outcome.Absent));
            Assert.That(Find(nodes).Outcome, Is.EqualTo(RecordNames.Outcome.Absent));
        }

        [Test]
        public void The_path_tells_apart_nodes_of_one_name_and_a_tie_is_never_guessed()
        {
            Node roomA = new Node("roomA"), roomB = new Node("ns:roomB");
            var nodes = new List<Node> { new Node("lamp", roomA), new Node("lamp", roomB) };
            Assert.That(Find(nodes, "roomB", "lamp").Item, Is.SameAs(nodes[1]), "namespace-blind");
            Assert.That(Find(nodes, "Scene", "roomA", "lamp").Item, Is.SameAs(nodes[0]), "a parent the file never had");
            Assert.That(Find(nodes, "roomC", "lamp").Outcome, Is.EqualTo(RecordNames.Outcome.Ambiguous));
            Assert.That(Find(nodes, "lamp").Item, Is.Null);
            Assert.That(Find(nodes.GetRange(0, 1), "roomC", "lamp").Item, Is.SameAs(nodes[0]), "one alone, wherever it sits");
        }
    }
}

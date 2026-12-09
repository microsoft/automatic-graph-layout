//-----------------------------------------------------------------------
// <copyright file="ClusterCancellationTests.cs" company="Microsoft">
//   (c) Microsoft Corporation.  All rights reserved.
// </copyright>
//-----------------------------------------------------------------------

using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using Microsoft.Msagl.Core;
using Microsoft.Msagl.Core.Geometry;
using Microsoft.Msagl.Core.Geometry.Curves;
using Microsoft.Msagl.Core.Routing;
using Microsoft.Msagl.Drawing;
using Microsoft.Msagl.Layout.Incremental;
using Microsoft.Msagl.Layout.Initial;
using Microsoft.Msagl.Layout.Layered;
using Microsoft.Msagl.Miscellaneous;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Microsoft.Msagl.UnitTests
{
    /// <summary>
    /// Tests cancellation propagation and thread-local token preservation during cluster layout.
    /// </summary>
    [TestClass]
    public class ClusterCancellationTests : MsaglTestBase
    {
        private sealed class TokenProbe : AlgorithmBase
        {
            protected override void RunInternal() { }
        }

        [TestMethod]
        [Description("Layered cluster layout preserves a worker's previous token")]
        public void LayeredLayout_PreservesWorkerToken()
        {
            VerifyWorkerTokenIsPreserved(CreateGraph(), new SugiyamaLayoutSettings(), new CancelToken());
        }

        [TestMethod]
        [Description("Layered cluster layout preserves a worker's canceled previous token")]
        public void LayeredLayout_PreservesCanceledWorkerToken()
        {
            VerifyWorkerTokenIsPreserved(CreateGraph(), new SugiyamaLayoutSettings(), new CancelToken { Canceled = true });
        }

        [TestMethod]
        [Description("Fallback cluster layout preserves a worker's previous token")]
        public void FallbackLayout_PreservesWorkerToken()
        {
            VerifyWorkerTokenIsPreserved(CreateDenseGraph(), CreateFallbackSettings(), new CancelToken());
        }

        [TestMethod]
        [Description("Fallback cluster layout preserves a worker's canceled previous token")]
        public void FallbackLayout_PreservesCanceledWorkerToken()
        {
            VerifyWorkerTokenIsPreserved(CreateDenseGraph(), CreateFallbackSettings(), new CancelToken { Canceled = true });
        }

        [TestMethod]
        [Description("A canceled cluster layout stops before estimating the aspect ratio")]
        public void LayeredLayout_HonorsCancellation()
        {
            OnFreshThread(() =>
            {
                var graph = CreateGraph();
                var settings = new SugiyamaLayoutSettings();
                var layout = new InitialLayoutByCluster(graph.GeometryGraph, settings);
                var current = new CancelToken();
                var previous = new CancelToken();
                var probe = new TokenProbe();
                layout.SetCancelToken(current);
                probe.SetCancelToken(previous);
                current.Canceled = true;

                Assert.ThrowsException<OperationCanceledException>(() => layout.LayoutComponent(settings, graph.GeometryGraph));
                Assert.AreSame(previous, probe.SetCancelToken(null));
            });
        }

        [TestMethod]
        [Description("Aspect ratio estimation works without a cancellation token")]
        public void EstimateAspectRatio_WithoutToken()
        {
            var layout = new LayeredLayout(CreateGraph().GeometryGraph, new SugiyamaLayoutSettings());
            Assert.IsTrue(layout.EstimateAspectRatio() > 0);
        }

        [TestMethod]
        [Description("Aspect ratio estimation works with an active cancellation token")]
        public void EstimateAspectRatio_WithActiveToken()
        {
            var layout = new LayeredLayout(CreateGraph().GeometryGraph, new SugiyamaLayoutSettings());
            Assert.IsTrue(layout.EstimateAspectRatio(new CancelToken()) > 0);
        }

        [TestMethod]
        [Description("Aspect ratio estimation honors a canceled token")]
        public void EstimateAspectRatio_HonorsCancellation()
        {
            var layout = new LayeredLayout(CreateGraph().GeometryGraph, new SugiyamaLayoutSettings());
            var canceled = new CancelToken { Canceled = true };
            Assert.ThrowsException<OperationCanceledException>(() => layout.EstimateAspectRatio(canceled));
        }

        [TestMethod]
        [Description("Aspect ratio estimation passes its token to the network simplex")]
        public void ApproximateDimensions_PassesCancellationToNetworkSimplex()
        {
            var engine = new LayeredLayoutEngine(CreateGraph().GeometryGraph, new SugiyamaLayoutSettings());
            var canceled = new CancelToken { Canceled = true };
            Assert.ThrowsException<OperationCanceledException>(() => engine.CalculateApproximateDimensions(canceled));
        }

        [TestMethod]
        [Description("Label placement uses the supplied token rather than the worker's token")]
        public void LabelPlacement_UsesSuppliedToken()
        {
            VerifyRoutingUsesSuppliedToken(EdgeRoutingMode.None, new CancelToken());
        }

        [TestMethod]
        [Description("Label placement does not inherit the worker's token when a null token is supplied")]
        public void LabelPlacement_UsesNullToken()
        {
            VerifyRoutingUsesSuppliedToken(EdgeRoutingMode.None, null);
        }

        [TestMethod]
        [Description("Label placement honors a canceled token")]
        public void LabelPlacement_HonorsCancellation()
        {
            VerifyRoutingHonorsCancellation(EdgeRoutingMode.None);
        }

        [TestMethod]
        [Description("Straight-line routing uses the supplied token rather than the worker's token")]
        public void StraightLineRouting_UsesSuppliedToken()
        {
            VerifyRoutingUsesSuppliedToken(EdgeRoutingMode.StraightLine, new CancelToken());
        }

        [TestMethod]
        [Description("Straight-line routing does not inherit the worker's token when a null token is supplied")]
        public void StraightLineRouting_UsesNullToken()
        {
            VerifyRoutingUsesSuppliedToken(EdgeRoutingMode.StraightLine, null);
        }

        [TestMethod]
        [Description("Straight-line routing honors a canceled token")]
        public void StraightLineRouting_HonorsCancellation()
        {
            VerifyRoutingHonorsCancellation(EdgeRoutingMode.StraightLine);
        }

        private static void VerifyWorkerTokenIsPreserved(Graph graph, SugiyamaLayoutSettings settings, CancelToken previous)
        {
            OnFreshThread(() =>
            {
                var current = new CancelToken();
                var layout = new InitialLayoutByCluster(graph.GeometryGraph, settings);
                var probe = new TokenProbe();
                layout.SetCancelToken(current);
                // A parallel worker can have a different thread-local token from its parent.
                // SetCancelToken checks cancellation, so install the token before canceling it.
                var wasCanceled = previous.Canceled;
                previous.Canceled = false;
                probe.SetCancelToken(previous);
                previous.Canceled = wasCanceled;

                layout.LayoutComponent(settings, graph.GeometryGraph);

                Assert.IsFalse(current.Canceled);
                Assert.AreSame(previous, probe.SetCancelToken(null));
            });
        }

        private static SugiyamaLayoutSettings CreateFallbackSettings()
        {
            var fallback = new FastIncrementalLayoutSettings();
            fallback.EdgeRoutingSettings.EdgeRoutingMode = EdgeRoutingMode.StraightLine;
            return new SugiyamaLayoutSettings { FallbackLayoutSettings = fallback };
        }

        private static void VerifyRoutingUsesSuppliedToken(EdgeRoutingMode mode, CancelToken current)
        {
            OnFreshThread(() =>
            {
                var graph = CreateGraph().GeometryGraph;
                var previous = new CancelToken();
                var probe = new TokenProbe();
                var settings = new SugiyamaLayoutSettings();
                settings.EdgeRoutingSettings.EdgeRoutingMode = mode;
                probe.SetCancelToken(previous);
                previous.Canceled = true;

                LayoutHelpers.RouteAndLabelEdges(graph, settings, graph.Edges, 0, current);
                Assert.AreSame(previous, probe.SetCancelToken(null));
            });
        }

        private static void VerifyRoutingHonorsCancellation(EdgeRoutingMode mode)
        {
            var graph = CreateGraph().GeometryGraph;
            var settings = new SugiyamaLayoutSettings();
            settings.EdgeRoutingSettings.EdgeRoutingMode = mode;
            var canceled = new CancelToken { Canceled = true };

            Assert.ThrowsException<OperationCanceledException>(() =>
                LayoutHelpers.RouteAndLabelEdges(graph, settings, graph.Edges, 0, canceled));
        }

        private static Graph CreateGraph()
        {
            var graph = new Graph();
            graph.AddEdge("0", "1");
            InitializeGeometry(graph);
            return graph;
        }

        private static Graph CreateDenseGraph()
        {
            var graph = new Graph();
            const int nodeCount = 32;
            // More than four edges per node triggers the fallback for a graph of this size.
            for (var i = 0; i < nodeCount; i++)
                for (var j = 1; j <= 5; j++)
                    graph.AddEdge(i.ToString(), ((i + j) % nodeCount).ToString());
            InitializeGeometry(graph);
            return graph;
        }

        private static void InitializeGeometry(Graph graph)
        {
            graph.CreateGeometryGraph();
            foreach (var node in graph.GeometryGraph.Nodes)
                node.BoundaryCurve = CurveFactory.CreateRectangle(40, 30, new Point(0, 0));
        }

        private static void OnFreshThread(Action action)
        {
            // Isolate thread-local tokens from the test runner and other tests.
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            }) { IsBackground = true };
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "The test worker did not finish.");
            if (failure != null)
                ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}

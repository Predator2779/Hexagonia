using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Hexagonia.Expedition.Tests
{
    /// <summary>Проверяет очередь сохранений во временной папке, не трогая сохранение игрока.</summary>
    public sealed class SaveQueueTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const int MaxFrames = 100000;
        private string _folder, _path;
        private object _queue;

        [Serializable]
        private sealed class Saved
        {
            public int credits;
            public List<SavedBody> bodies;
        }

        [Serializable]
        private sealed class SavedBody
        {
            public int bodyId;
            public int[] cells;
        }

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "hexagonia-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _path = Path.Combine(_folder, "run.gz");
            _queue = Activator.CreateInstance(Find("SaveQueue"), true);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_folder, true);

        [Test]
        public void StartedSaveReachesDiskBeforeNewestWaitingOne()
        {
            Add(1);
            Assert.IsTrue(Advance());
            Assert.IsTrue(Busy);
            Add(2);
            Add(3);

            var written = new List<int>();
            for (int frame = 0; Busy && frame < MaxFrames; frame++)
            {
                object current = Writing;
                Assert.IsTrue(Advance());
                // Пока файл заменяется в фоне, открывать его нельзя.
                if (Writing != current) written.Add(Read().credits);
            }

            Assert.IsFalse(Busy);
            // Второй снимок устарел, пока ждал. Начатый первый не потерян.
            Assert.AreEqual(new[] { 1, 3 }, written.ToArray());
            Assert.AreEqual(1, Directory.GetFiles(_folder).Length);
            Saved saved = Read();
            Assert.AreEqual(BodyCount, saved.bodies.Count);
            Assert.AreEqual(BodyCount, saved.bodies[^1].bodyId);
            Assert.AreEqual(CellCount, saved.bodies[^1].cells.Length);
        }

        [Test]
        public void FinishWritesNewestSaveAtOnce()
        {
            Add(1);
            Advance();
            Add(2);

            Assert.IsTrue(Finish());

            Assert.IsFalse(Busy);
            Assert.AreEqual(2, Read().credits);
            Assert.IsTrue(Finish());
        }

        [Test]
        public void FinishDuringFileReplacementKeepsNewestSave()
        {
            Add(1);
            Assert.IsTrue(Finish());
            Add(2);
            for (int frame = 0; Busy && !File.Exists(_path + ".tmp") && frame < MaxFrames; frame++)
                Assert.IsTrue(Advance());
            Add(3);

            Assert.IsTrue(Finish());

            Assert.AreEqual(3, Read().credits);
            Assert.AreEqual(1, Directory.GetFiles(_folder).Length);
        }

        [Test]
        public void RepeatedRequestInOneFrameIsWrittenOnce()
        {
            Add(1);
            Add(2);
            var waiting = _queue.GetType().GetField("_waiting", Members);
            Assert.IsNull(waiting.GetValue(_queue));
            Assert.IsTrue(Finish());
            Assert.AreEqual(2, Read().credits);
        }

        [Test]
        public void FailedWriteIsReportedAndKeepsPreviousFile()
        {
            Add(1);
            Assert.IsTrue(Finish());
            Add(2, Path.Combine(_folder, "missing", "run.gz"));

            Assert.IsFalse(Finish());

            Assert.IsFalse(Busy);
            Assert.AreEqual(1, Read().credits);
        }

        private const int BodyCount = 40;
        private const int CellCount = 4000;

        // RunArchive находится в Assembly-CSharp, которая недоступна через ссылку asmdef тестов.
        private static Type Find(string name) =>
            Type.GetType($"Hexagonia.Expedition.RunArchive+{name}, Assembly-CSharp", true);

        private object Writing => _queue.GetType().GetField("_writing", Members).GetValue(_queue);
        private bool Busy => (bool)_queue.GetType().GetProperty("Busy", Members).GetValue(_queue);
        private bool Advance() => (bool)_queue.GetType().GetMethod("Advance", Members).Invoke(_queue, null);
        private bool Finish() => (bool)_queue.GetType().GetMethod("Finish", Members).Invoke(_queue, null);

        private void Add(int credits, string path = null)
        {
            var header = Activator.CreateInstance(Find("SnapshotHeader"), true);
            header.GetType().GetField("credits").SetValue(header, credits);
            var bodyType = Find("Body");
            var bodies = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(bodyType));
            for (int i = 1; i <= BodyCount; i++)
            {
                var body = Activator.CreateInstance(bodyType, true);
                bodyType.GetField("bodyId").SetValue(body, i);
                bodyType.GetField("cells").SetValue(body, new int[CellCount]);
                bodies.Add(body);
            }
            var save = Activator.CreateInstance(Find("PendingSave"), Members, null,
                new[] { header, bodies, path ?? _path }, null);
            _queue.GetType().GetMethod("Add", Members).Invoke(_queue, new[] { save });
        }

        private Saved Read()
        {
            using var file = File.OpenRead(_path);
            using var stream = new GZipStream(file, CompressionMode.Decompress);
            using var reader = new StreamReader(stream);
            return JsonUtility.FromJson<Saved>(reader.ReadToEnd());
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace WiringSystemDiagrammer.Core
{
    /// <summary>編集中の図面。変更後に Commit を呼ぶと履歴に積まれ、Undo / Redo の対象になる。</summary>
    public class ProjectDocument
    {
        private const int MaxHistory = 100;
        private readonly List<string> _history = new List<string>();
        private int _index;
        private string _saved;

        public ProjectDocument()
        {
            Reset(new Project(), null);
        }

        public Project Project { get; private set; }
        public string FilePath { get; private set; }

        /// <summary>開いた図面ファイルに埋め込まれていたコネクタ画像。</summary>
        public List<ConnectorImage> EmbeddedImages { get; private set; }
        public bool IsDirty { get { return _history[_index] != _saved; } }
        public bool CanUndo { get { return 0 < _index; } }
        public bool CanRedo { get { return _index < _history.Count - 1; } }

        public event EventHandler Changed;

        public void New()
        {
            Reset(new Project(), null);
            Raise();
        }

        public void Open(string path)
        {
            var project = XmlStore.LoadProject(path);
            var images = project.Images;
            project.Images = null;
            Reset(project, path);
            EmbeddedImages = images ?? new List<ConnectorImage>();
            Raise();
        }

        /// <param name="availableImages">利用できるコネクタ画像。図面で使っているものだけを埋め込む。</param>
        public void Save(string path, IEnumerable<ConnectorImage> availableImages)
        {
            var available = availableImages.ToList();
            var used = Project.AllTerminations().Select(end => ConnectorImage.Match(available, end))
                .Where(i => i != null).Distinct().ToList();
            var file = XmlStore.Clone(Project);
            file.Images = used;
            file.FormatVersion = file.RequiredFormatVersion;
            XmlStore.Save(path, file);
            EmbeddedImages = used;
            FilePath = path;
            _saved = _history[_index];
            Raise();
        }

        public void Commit()
        {
            var state = XmlStore.ToXml(Project);
            if (state != _history[_index])
            {
                _history.RemoveRange(_index + 1, _history.Count - _index - 1);
                _history.Add(state);
                if (MaxHistory < _history.Count) _history.RemoveAt(0);
                _index = _history.Count - 1;
            }
            Raise();
        }

        public void Undo()
        {
            if (CanUndo) Restore(_index - 1);
        }

        public void Redo()
        {
            if (CanRedo) Restore(_index + 1);
        }

        private void Restore(int index)
        {
            _index = index;
            Project = XmlStore.FromXml<Project>(_history[index]);
            Raise();
        }

        private void Reset(Project project, string path)
        {
            Project = project;
            FilePath = path;
            EmbeddedImages = new List<ConnectorImage>();
            _history.Clear();
            _history.Add(XmlStore.ToXml(project));
            _index = 0;
            _saved = _history[0];
        }

        private void Raise()
        {
            var handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}

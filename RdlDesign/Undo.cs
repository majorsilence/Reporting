

using System;
using System.Collections;
using System.Collections.Generic;
using System.Xml;
using Majorsilence.Reporting.RdlDesign.Resources;

namespace Majorsilence.Reporting.RdlDesign
{
	internal class Undo
	{ 
		Stack _actions;
		Stack _redoActions;						// what has been undone, most recent on top
		UndoGroup _replay = null;				// while an undo or redo runs: the changes it makes
		XmlDocument _doc;
		UndoGroup _currentUndoGroup = null;
		object _pState=null;					// state saved with previous changing event
		int _UndoLevels;
		bool _GroupsOnly=false;

		internal Undo(XmlDocument doc, int levels)
		{ 
			_doc = doc;
			_UndoLevels = levels;				// we don't currently support; need to write special Stack
			_doc.NodeChanging += NodeChanging;
			_doc.NodeChanged += NodeChanged;
			_doc.NodeInserting += NodeChanging;
			_doc.NodeInserted += NodeChanged;
			_doc.NodeRemoving += NodeChanging;
			_doc.NodeRemoved += NodeChanged;
			_actions = new Stack();
			_redoActions = new Stack();
		}

		internal bool GroupsOnly
		{
			get {return _GroupsOnly;}
			set {_GroupsOnly = value;}
		}

		internal bool CanUndo
		{
			get {return _actions.Count > 0;}
		}

		internal bool CanRedo
		{
			get {return _redoActions.Count > 0;}
		}

		internal string Description
		{
			get
			{
				if (_actions.Count == 0)
					return "";

				UndoItem ui = (UndoItem) _actions.Peek();
				return ui.GetDescription();
			}
		}

		internal void Reset()
		{
			_actions.Clear();
			_redoActions.Clear();
		}

		private void NodeChanging(object sender, XmlNodeChangedEventArgs e)
		{
			// (an undo or redo records the previous state too: it is what reverses it)
			switch (e.Action)
			{
				case XmlNodeChangedAction.Insert:
					_pState = NodeInsertedUndo.PreviousState(e);
					break;
				case XmlNodeChangedAction.Remove:
					_pState = NodeRemovedUndo.PreviousState(e);
					break;
				case XmlNodeChangedAction.Change:
					_pState = NodeChangedUndo.PreviousState(e);
					break;
				default:
					throw new Exception(Strings.Undo_Error_UnknownAction);
			}
		}

		private void NodeChanged(object sender, XmlNodeChangedEventArgs e)
		{
			if (_replay != null)
			{
				// the change is the result of an undo (or redo): it isn't a new action, but
				// reversing it is how the undo is redone (or the redo undone again)
				_replay.AddUndoItem(ItemFor(e));
				_pState = null;
				return;
			}

			// the report has moved on: what was undone no longer applies to it
			_redoActions.Clear();

			UndoItem undo = ItemFor(e);
			_pState = null;
			if (_currentUndoGroup != null)
			{
				_currentUndoGroup.AddUndoItem(undo);
			}
			else if (GroupsOnly)
			{
				_pState = null;
			}
			else
			{
				_actions.Push(undo);
			}
		}

		// The item that reverses the change the event reports.
		private UndoItem ItemFor(XmlNodeChangedEventArgs e)
		{
			switch (e.Action)
			{
				case XmlNodeChangedAction.Insert:
					return new NodeInsertedUndo(e, _pState);
				case XmlNodeChangedAction.Remove:
					return new NodeRemovedUndo(e, _pState);
				case XmlNodeChangedAction.Change:
					return new NodeChangedUndo(e, _pState);
				default:
					throw new Exception(Strings.Undo_Error_UnknownAction);
			}
		}

		internal void undo()
		{
			undo(null);
		}

		// Undoes the last action; nodes touched by the undo are added to affected (when supplied).
		internal void undo(List<XmlNode> affected)
		{
			Replay(_actions, _redoActions, affected);
		}

		// Redoes the last action undone; nodes touched by the redo are added to affected (when supplied).
		internal void redo(List<XmlNode> affected)
		{
			Replay(_redoActions, _actions, affected);
		}

		// Takes the top action off one history and reverses it. The changes that makes are kept, as
		// one action under the same description, on the other history: undo feeds redo and redo undo.
		private void Replay(Stack from, Stack to, List<XmlNode> affected)
		{
			if (from.Count == 0)
				return;

			UndoItem undoItem = (UndoItem)from.Pop();

			_replay = new UndoGroup(undoItem.GetDescription());
			try
			{
				undoItem.Undo();
			}
			finally
			{
				if (_replay.Count > 0)
					to.Push(_replay);
				_replay = null;
			}
			if (affected != null)
				undoItem.CollectAffected(affected);
		}

		internal void StartUndoGroup(String description)
		{
			UndoGroup ug = new UndoGroup(description);
			_currentUndoGroup = ug;
			_actions.Push(ug);
		}
		
		internal void EndUndoGroup()
		{
			EndUndoGroup(true);			// we want to keep the undo items on the stack
		}	

		internal void EndUndoGroup(bool keepChanges)
		{
			if (_currentUndoGroup == null)
				return;

			// group contains no items; or user doesn't want changes to part of undo
			//   
			if (_currentUndoGroup.Count == 0 || !keepChanges)	
			{
				UndoGroup ug = _actions.Pop() as UndoGroup;	// get rid of the empty group
				if (ug != _currentUndoGroup)		
					throw new Exception(Strings.Undo_Error_EndGroupNotMatchStartGroup);
			}
			_currentUndoGroup = null;
		}
	}

    internal interface UndoItem
    {
        void Undo();
        // adds the nodes changed by Undo (call after Undo)
        void CollectAffected(List<XmlNode> nodes);
        String GetDescription();
    }

    internal class NodeInsertedUndo : UndoItem
    {
        XmlNode iNode;
        XmlNode _parentAtUndo;

        public NodeInsertedUndo(XmlNodeChangedEventArgs e, object previous)
        {
            iNode = e.Node;
        }

        public void Undo()
        {
            XmlNode parent = iNode.ParentNode;
            _parentAtUndo = parent;
			if (parent == null)		// happens with attributes but doesn't affect the undo??
			{
				return;
			}
            parent.RemoveChild(iNode);
        }

        public void CollectAffected(List<XmlNode> nodes)
        {
            if (_parentAtUndo != null)
                nodes.Add(_parentAtUndo);
        }

        public String GetDescription()
        {
			return Strings.NodeInsertedUndo_GetDescription_insert;	// could be more explicit using XmlNodeType but ...
        }
	
		static internal object PreviousState(XmlNodeChangedEventArgs e)
		{
			return null;
		}
	}

    internal class NodeRemovedUndo : UndoItem
    {
        internal XmlNode removedNode;
        internal XmlNode parentNode;
        internal XmlNode nextSibling;

        internal NodeRemovedUndo(XmlNodeChangedEventArgs e, object previous)
        {
            removedNode = e.Node;
            parentNode = e.OldParent;
            nextSibling = previous as XmlNode;
        }

        public void Undo()
        {
            parentNode.InsertBefore(removedNode, nextSibling);
        }

        public void CollectAffected(List<XmlNode> nodes)
        {
            nodes.Add(removedNode);
        }

        public String GetDescription()
        {
			return Strings.NodeRemovedUndo_GetDescription_remove;		// could be more specific using NodeType
        }

		static internal object PreviousState(XmlNodeChangedEventArgs e)
		{
			return e.Node.NextSibling;
		}
	}


    /**
     * Can be used for both CharacterData and ProcessingInstruction nodes.
     */
    internal class NodeChangedUndo : UndoItem
    {
        String oldValue;
        XmlNode node;

        internal NodeChangedUndo(XmlNodeChangedEventArgs e, object pValue)
        {
			oldValue = pValue as string;
            node = e.Node;		
        }

        public void Undo()
        {
			node.Value = oldValue;
        }

        public void CollectAffected(List<XmlNode> nodes)
        {
            nodes.Add(node);
        }

        public String GetDescription()
        {
			return Strings.NodeChangedUndo_GetDescription_change;
        }
	
		static internal object PreviousState(XmlNodeChangedEventArgs e)
		{
			return e.Node.Value;
		}
	}

    /**
     * Groups several undo events into one transaction.  Needed when one
	 * user action corresponds to multiple dom events
     * */
    internal class UndoGroup : UndoItem
    {
        string description;
        List<UndoItem> undoItems = new List<UndoItem>();

        internal UndoGroup(String description)
        {
            this.description = description;
        }

        internal void AddUndoItem(UndoItem ui)
        {
            undoItems.Add(ui);
        }

		internal int Count
		{
			get {return undoItems.Count;}
		}

        public void Undo()
        {
			// loop thru group items backwards
			for (int i=undoItems.Count-1; i >= 0; i--)
            {
				UndoItem ui = undoItems[i] as UndoItem;
                ui.Undo();
            }
        }

        public void CollectAffected(List<XmlNode> nodes)
        {
            foreach (UndoItem ui in undoItems)
                ui.CollectAffected(nodes);
        }

        public String GetDescription()
        {
            return description;
        }
    }

}
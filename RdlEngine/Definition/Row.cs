

using System;
using System.Xml;

namespace Majorsilence.Reporting.Rdl
{
	///<summary>
	/// A Row in a data set.
	///</summary>
	internal class Row
	{
		int _RowNumber;		// Original row #
		int _Level;			// Usually 0; set when row is part of group with ParentGroup (ie recursive hierarchy)
		GroupEntry _GroupEntry;		//   like level; 
		Rows _R;			// Owner of row collection
		object[] _Data;		// Row of data
		bool[] _DataPresent;	// Whether each column was supplied in the data (null is a value)
		internal Textbox PageSource;	// the body textbox a page-header expression wrapper came from
	
		internal Row(Rows r, Row rd)			// Constructor that uses existing Row data
		{
			_R = r;
			_Data = rd.Data;
			_DataPresent = rd._DataPresent;
			_Level = rd.Level;
		}

		internal Row(Rows r, int columnCount)
		{
			_R = r;
			_Data = new object[columnCount];
			_DataPresent = new bool[columnCount];
			_Level=0;
		}

		internal bool IsColumnPresent(int columnNumber)
		{
			if (columnNumber < 0 || _DataPresent == null || columnNumber >= _DataPresent.Length)
				return false;
			return _DataPresent[columnNumber];
		}

		internal void SetColumnPresent(int columnNumber)
		{
			if (columnNumber >= 0 && _DataPresent != null && columnNumber < _DataPresent.Length)
				_DataPresent[columnNumber] = true;
		}

		internal object[] Data
		{
			get { return  _Data; }
			set { _Data = value; }
		}

		internal Rows R
		{
			get { return  _R; }
			set { _R = value; }
		}

		internal GroupEntry GroupEntry
		{
			get { return  _GroupEntry; }
			set {  _GroupEntry = value; }
		}

		internal int Level
		{
			get { return  _Level; }
			set {  _Level = value; }
		}

		internal int RowNumber
		{
			get { return  _RowNumber; }
			set {  _RowNumber = value; }
		}
	}
}

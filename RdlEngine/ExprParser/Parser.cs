
using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Xml;
using System.Reflection;
using Majorsilence.Reporting.RdlEngine.Resources;
using Majorsilence.Reporting.Rdl;
using System.Threading.Tasks;


namespace Majorsilence.Reporting.Rdl
{
	/// <summary>A scope naming one detail row, for an aggregate in a detail row with no scope.</summary>
	[Serializable]
	internal sealed class DetailRowScope
	{
		internal static readonly DetailRowScope Instance = new DetailRowScope();
		private DetailRowScope() { }
	}

	/// <summary>
	/// <p>Language parser.   Recursive descent parser.  Precedence of operators
	/// is handled by starting with lowest precedence and calling down recursively
	/// to the highest.</p>
	/// AND/OR
	/// NOT
	/// relational operators, eq, ne, lt, lte, gt, gte
	/// +, -
	/// *, /, %
	/// ^ (exponentiation)
	/// unary +, -
	/// parenthesis (...)
	/// <p>
	/// In BNF the language grammar is:</p>
	///	<code>
	/// Expr: Term ExprRhs
	/// ExprRhs: PlusMinusOperator Term ExprRhs
	/// Term: Factor TermRhs
	/// TermRhs: MultDivOperator Factor TermRhs
	/// Factor: ( Expr ) | BaseType | - BaseType | - ( Expr )
	/// BaseType: FuncIdent | NUMBER | QUOTE   
	/// FuncIDent: IDENTIFIER ( [Expr] [, Expr]*) | IDENTIFIER
	/// PlusMinusOperator: + | -
	/// MultDivOperator: * | /
	///	</code>
	///	
	/// </summary>
	internal class Parser
	{
		static internal long Counter;			// counter used for unique expression count
		private TokenList tokens;
		private Stack operandStack = new Stack();
		private Stack operatorStack = new Stack();
		private Token curToken=null;
		private NameLookup idLookup=null;
        private List<ICacheData> _DataCache;
		private bool _InAggregate;
		private DataSetDefn inAggregateDataSet = null;
		private bool _NoAggregate=false;

		/// <summary>
		/// Parse an expression.
		/// </summary>
        internal Parser(List<ICacheData> c) 
		{
			_DataCache = c;
		}

		/// <summary>
		/// Returns a parsed Expression
		/// </summary>
		/// <param name="lu">The NameLookUp class used to resolve names.</param>
		/// <param name="expr">The expression to be parsed.</param>
		/// <returns>An expression that can be run after validation and binding.</returns>
		internal async Task<IExpr> Parse(NameLookup lu, string expr)
		{
			_InAggregate = false;

			if (!Expression.IsExpression(expr))
				return new Constant(expr);		//   this is a constant value

			idLookup = lu;	
			IExpr e = await ParseExpr(new StringReader(expr)).ConfigureAwait(false);
			
			if (e == null)					// Didn't get an expression?
				e = new Constant(expr);		//  then provide a constant

			return e;
		}

		internal bool NoAggregateFunctions
		{	// marked true when in an aggregate function 
			get {return _NoAggregate;}
			set {_NoAggregate = value;}
		}

		private static string GetLocationInfo(Token token)
		{
			return string.Format(Strings.Parser_ErrorP_AtColumn, token.StartCol);
		}

		private static string GetLocationInfoWithValue(Token token)
		{
			return string.Format(Strings.Parser_ErrorP_FoundValue, token.Value) + GetLocationInfo(token);
		}

		/// <summary>
		/// Returns a parsed DPL instance.
		/// </summary>
		/// <param name="reader">The TextReader value to be parsed.</param>
		/// <returns>A parsed Program instance.</returns>
		private async Task<IExpr> ParseExpr(TextReader reader)
		{
			IExpr result=null;
			Lexer lexer = new Lexer(reader);
			tokens = lexer.Lex();

			if (tokens.Peek().Type == TokenTypes.EQUAL)
			{
				tokens.Extract();		// skip over the equal
				curToken = tokens.Extract();	// set up the first token
				result = await MatchExprAndOr().ConfigureAwait(false);	// start with lowest precedence and work up
			}

			if (curToken.Type != TokenTypes.EOF)
				throw new ParserException(Strings.Parser_ErrorP_EndExpressionExpected + GetLocationInfo(curToken));

			return result;
		}

		// ExprAndOr: 
		private async Task<IExpr> MatchExprAndOr()
		{
			TokenTypes t;			// remember the type

			IExpr lhs;
			lhs = await MatchExprNot().ConfigureAwait(false);
			IExpr result = lhs;			// in case we get no matches
			while ((t = curToken.Type) == TokenTypes.AND || t == TokenTypes.OR)
			{
				curToken = tokens.Extract();
				IExpr rhs;
				rhs = await MatchExprNot().ConfigureAwait(false);

				switch(t)
				{
					case TokenTypes.AND:
						result = new FunctionAnd(lhs, rhs);
						break;
					case TokenTypes.OR:
						result = new FunctionOr(lhs, rhs);
						break;
				}
				lhs = result;		// in case we have more AND/OR s
			}

			return result;
		}
		
		private async Task<IExpr> MatchExprNot()
		{
			TokenTypes t;			// remember the type
			t = curToken.Type;
			if (t == TokenTypes.NOT)
			{
				curToken = tokens.Extract();
			}
			IExpr result = await MatchExprRelop().ConfigureAwait(false);
			if (t == TokenTypes.NOT)
			{
				result = new FunctionNot(result);
			}
			return result;
		}

		// ExprRelop: 
		private async Task<IExpr> MatchExprRelop()
		{
			TokenTypes t;           // remember the type
			IExpr result = null;
			IExpr lhs;
			lhs = await MatchExprAddSub().ConfigureAwait(false);
			result = lhs;			// in case we get no matches
			while (true)
			{
				bool isOperator = false;
				t = curToken.Type;
				// VB "Is" comparison ("X Is Nothing"): the lexer sees a plain identifier, so
				// recognise it here and keep its strict nothing semantics.
				if (t == TokenTypes.IDENTIFIER
					&& string.Equals(curToken.Value, "Is", StringComparison.OrdinalIgnoreCase))
				{
					isOperator = true;
					t = TokenTypes.EQUAL;
				}
				else if (t != TokenTypes.EQUAL &&
					t != TokenTypes.NOTEQUAL &&
					t != TokenTypes.GREATERTHAN &&
					t != TokenTypes.GREATERTHANOREQUAL &&
					t != TokenTypes.LESSTHAN &&
					t != TokenTypes.LESSTHANOREQUAL &&
					t != TokenTypes.LIKE)
				{
					break;
				}
				curToken = tokens.Extract();
				IExpr rhs;
				rhs = await MatchExprAddSub().ConfigureAwait(false);

				switch(t)
				{
					case TokenTypes.EQUAL:
						result = isOperator ? new FunctionRelopIs(lhs, rhs) : new FunctionRelopEQ(lhs, rhs);
						break;
					case TokenTypes.NOTEQUAL:
						result = new FunctionRelopNE(lhs, rhs);
						break;
					case TokenTypes.GREATERTHAN:
						result = new FunctionRelopGT(lhs, rhs);
						break;
					case TokenTypes.GREATERTHANOREQUAL:
						result = new FunctionRelopGTE(lhs, rhs);
						break;
					case TokenTypes.LESSTHAN:
						result = new FunctionRelopLT(lhs, rhs);
						break;
					case TokenTypes.LESSTHANOREQUAL:
						result = new FunctionRelopLTE(lhs, rhs);
						break;
					case TokenTypes.LIKE:
						result = new FunctionRelopLike(lhs, rhs);
						break;
				}
				lhs = result;		// in case we continue the loop
			}
			return result;
		}

		// ExprAddSub: PlusMinusOperator Term ExprRhs
		private async Task<IExpr> MatchExprAddSub()
		{
			TokenTypes t;           // remember the type
			IExpr result=null;
			IExpr lhs;
			lhs = await MatchExprIntDiv().ConfigureAwait(false);
			result = lhs;			// in case we get no matches
			while ((t = curToken.Type) == TokenTypes.PLUS || t == TokenTypes.PLUSSTRING || t == TokenTypes.MINUS)
			{
				curToken = tokens.Extract();
				IExpr rhs;
				rhs = await MatchExprIntDiv().ConfigureAwait(false);
				TypeCode lt = lhs.GetTypeCode();
				TypeCode rt = rhs.GetTypeCode();
				bool bDecimal = (rt == TypeCode.Decimal &&
					lt == TypeCode.Decimal);
                bool bInt32 = (rt == TypeCode.Int32 &&
                    lt == TypeCode.Int32);
				bool bObject = (rt == TypeCode.Object ||
					lt == TypeCode.Object);
				bool bString = !bObject && (rt == TypeCode.String ||
					lt == TypeCode.String);

				switch(t)
				{
					case TokenTypes.PLUSSTRING:
						result = new FunctionPlusString(lhs, rhs);
						break;
					case TokenTypes.PLUS:
                        if (bDecimal)
                            result = new FunctionPlusDecimal(lhs, rhs);
                        else if (FunctionPlusUntyped.Handles(lhs, rhs))
                            result = new FunctionPlusUntyped(lhs, rhs);
                        else if (bObject)
                            result = new FunctionPlusDynamic(lhs, rhs);
                        else if (bString)
                            result = new FunctionPlusString(lhs, rhs);
                        else if (bInt32)
                            result = new FunctionPlusInt32(lhs, rhs);
                        else
                            result = new FunctionPlus(lhs, rhs);
						break;
					case TokenTypes.MINUS:
						if (bDecimal)
							result = new FunctionMinusDecimal(lhs, rhs);
                        else if (bInt32)
                            result = new FunctionMinusInt32(lhs, rhs);
                        else
							// A String-typed operand is routinely a parameter or field whose
							// declared type is String but whose values are numeric
							// ("=Parameters!Count.Value - 1"); SSRS coerces at runtime, so
							// defer to FunctionMinus's numeric evaluation instead of refusing.
							result = new FunctionMinus(lhs, rhs);
						break;
				}
				lhs = result;		// in case continue in the loop
			}
			return result;
		}

		// IntDivRhs: "\" Term IntDivRhs. VB ranks integer division below * and /, so
		// 7 \ 2 * 2 is 7 \ 4.
		private async Task<IExpr> MatchExprIntDiv()
		{
			IExpr lhs = await MatchExprMultDiv().ConfigureAwait(false);
			while (curToken.Type == TokenTypes.BACKSLASH)
			{
				curToken = tokens.Extract();
				IExpr rhs = await MatchExprMultDiv().ConfigureAwait(false);
				lhs = new FunctionIntDiv(lhs, rhs);
			}
			return lhs;
		}

		// TermRhs: MultDivOperator Factor TermRhs
		private async Task<IExpr> MatchExprMultDiv()
		{
			IExpr result = null;
			TokenTypes t;			// remember the type
			IExpr lhs;
			lhs = await MatchExprExp().ConfigureAwait(false);
			result = lhs;			// in case we get no matches
			while ((t = curToken.Type) == TokenTypes.FORWARDSLASH ||
				t == TokenTypes.STAR ||
				t == TokenTypes.MODULUS)
			{
				curToken = tokens.Extract();
				IExpr rhs;
				rhs = await MatchExprExp().ConfigureAwait(false);
				bool bDecimal = (rhs.GetTypeCode() == TypeCode.Decimal &&
					lhs.GetTypeCode() == TypeCode.Decimal);
				switch (t)
				{
					case TokenTypes.FORWARDSLASH:
						if (bDecimal)
							result = new FunctionDivDecimal(lhs, rhs);	
						else
							result = new FunctionDiv(lhs, rhs);	
						break;
					case TokenTypes.STAR:
						if (bDecimal)
							result = new FunctionMultDecimal(lhs, rhs);
						else
							result = new FunctionMult(lhs, rhs);
						break;
					case TokenTypes.MODULUS:
						result = new FunctionModulus(lhs, rhs);
						break;
				}
				lhs = result;		// in case continue in the loop
			}

			return result;
        }

		// TermRhs: ExpOperator Factor TermRhs
		private async Task<IExpr> MatchExprExp()
		{
            IExpr result = null;
            IExpr lhs;
			lhs = await MatchExprUnary().ConfigureAwait(false);
			if (curToken.Type == TokenTypes.EXP)
			{
				curToken = tokens.Extract();
				IExpr rhs;
				rhs = await MatchExprUnary().ConfigureAwait(false);
				result = new FunctionExp(lhs, rhs);	
			}
			else
				result = lhs;

			return result;
		}
		
		private async Task<IExpr> MatchExprUnary()
		{
			IExpr result = null;
			TokenTypes t;			// remember the type
			t = curToken.Type;
			if (t == TokenTypes.PLUS || t == TokenTypes.MINUS)
			{
				curToken = tokens.Extract();
			}
            result = await MatchTextTest(await MatchExprParen().ConfigureAwait(false)).ConfigureAwait(false);
			if (t == TokenTypes.MINUS)
			{
				if (result.GetTypeCode() == TypeCode.Decimal)
					result = new FunctionUnaryMinusDecimal(result);
				else if (result.GetTypeCode() == TypeCode.Int32)
					result = new FunctionUnaryMinusInteger(result);
				else
					result = new FunctionUnaryMinus(result);
			}

			return result;
		}
		
		private static readonly string[] TextTests = { "Contains", "StartsWith", "EndsWith" };

		/// <summary>
		/// Contains, StartsWith and EndsWith called on a text, as in
		/// Join(Parameters!P.Value, ", ").Contains("x"); any other expression is returned as it is.
		/// </summary>
		private async Task<IExpr> MatchTextTest(IExpr text)
		{
			if (curToken.Type != TokenTypes.DOT || text == null || text.GetTypeCode() is not (TypeCode.String or TypeCode.Object))
				return text;
			Token name = tokens.Peek();
			string test = name.Type != TokenTypes.IDENTIFIER ? null
				: Array.Find(TextTests, m => string.Equals(m, name.Value, StringComparison.OrdinalIgnoreCase));
			if (test == null)
				return text;
			tokens.Extract();
			if (tokens.Peek().Type != TokenTypes.LPAREN)
			{	// not a call; put the name back and let the caller report it
				tokens.Push(name);
				return text;
			}
			tokens.Extract();
			curToken = tokens.Extract();
			IExpr value = await MatchExprAndOr().ConfigureAwait(false);
			if (curToken.Type != TokenTypes.RPAREN)
				throw new ParserException(Strings.Parser_ErrorP_BracketExpected + GetLocationInfoWithValue(curToken));
			curToken = tokens.Extract();
			return new FunctionSystem(typeof(VBFunctions).FullName, "Text" + test, new[] { text, value }, TypeCode.Boolean);
		}

		// Factor: ( Expr ) | BaseType | - BaseType | - ( Expr )
		private async Task<IExpr> MatchExprParen()
		{
			IExpr result = null;
            // Match- ( Expr )
            if (curToken.Type == TokenTypes.LPAREN)
			{	// trying to match ( Expr )
				curToken = tokens.Extract();
				result = await MatchExprAndOr().ConfigureAwait(false);
				if (curToken.Type != TokenTypes.RPAREN)
					throw new ParserException(Strings.Parser_ErrorP_BracketExpected + GetLocationInfoWithValue(curToken));
				curToken = tokens.Extract();
			}
			else
				result = await MatchBaseType().ConfigureAwait(false);

			// Member calls, properties and indexes can follow any complete expression.
			return await MatchPostfixCalls(result).ConfigureAwait(false);
		}

		// BaseType: FuncIdent | NUMBER | QUOTE   - note certain types are restricted in expressions
		private async Task<IExpr> MatchBaseType()
		{
			var r = await MatchFuncIDent().ConfigureAwait(false);

            if (r.match)
				return r.result;

			switch (curToken.Type)
			{
				case TokenTypes.NUMBER:
					r.result = new ConstantDecimal(curToken.Value);
					break;
				case TokenTypes.DATETIME:
					r.result = new ConstantDateTime(curToken.Value);
					break;
				case TokenTypes.DOUBLE:
					r.result = new ConstantDouble(curToken.Value);
					break;
				case TokenTypes.INTEGER:
					// A real Crystal formula idiom pads a value to a fixed width by adding
					// a large constant before taking a substring, e.g. CStr({X} +
					// 10000000000) - the literal itself has no decimal point so the lexer
					// tokenizes it INTEGER, but 10 billion exceeds Int32.MaxValue (~2.1
					// billion) and ConstantInteger's constructor (a direct
					// Convert.ToInt32(v)) throws "Value was either too large or too small
					// for an Int32" - confirmed via the exact matching .NET message text,
					// not guessed. A double represents integers exactly up to 2^53, so any
					// literal too large for Int32 but within that range converts losslessly
					// here; only literals beyond even that (unseen in this corpus) would
					// still be lossy, same as Double already is generally.
					r.result = long.TryParse(curToken.Value, out long lv) && (lv < int.MinValue || lv > int.MaxValue)
						? new ConstantDouble(curToken.Value)
						: new ConstantInteger(curToken.Value);
					break;
				case TokenTypes.QUOTE:
					r.result = new ConstantString(curToken.Value);
					break;
				default:
					throw new ParserException(Strings.Parser_ErrorP_IdentifierExpected + GetLocationInfoWithValue(curToken));
			}
			curToken = tokens.Extract();

			return r.result;
		}

		// FuncIDent: IDENTIFIER ( [Expr] [, Expr]*) | IDENTIFIER
		private async Task<(bool match, IExpr result)> MatchFuncIDent()
		{
			IExpr e;
			string fullname;			// will hold the full name
			string method;				// will hold method name or second part of name
			string firstPart;			// will hold the collection name
			string thirdPart;			// will hold third part of name
			bool bOnePart;				// simple name: no ! or . in name

			IExpr result = null;

			if (curToken.Type != TokenTypes.IDENTIFIER)
				return (false, result);

			// Disentangle method calls from collection references
			Token nameToken = curToken;
			curToken = tokens.Extract();
			method = fullname = SplitOffMethod(nameToken);

			// Break the name into parts
			char[] breakChars = new char[] {'!', '.'};

			int posBreak = method.IndexOfAny(breakChars);
			if (posBreak > 0)
			{
				bOnePart = false;
				firstPart = method.Substring(0, posBreak);
				method = method.Substring(posBreak+1);		// rest of expression
			}
			else
			{
				bOnePart = true;
				firstPart = method;
			}

			posBreak = method.IndexOf('.');
            if (posBreak > 0)
            {
                thirdPart = method.Substring(posBreak + 1);	// rest of expression
                method = method.Substring(0, posBreak);
            }
	            else
	            {
	                thirdPart = null;
	            }

	            SplitMemberChain(nameToken, firstPart, ref thirdPart);

			if (curToken.Type != TokenTypes.LPAREN) switch (firstPart.ToLowerInvariant())
			{
				case "fields":
					Field f = null;

					if (inAggregateDataSet != null)
					{
						f = inAggregateDataSet.Fields == null ? null : inAggregateDataSet.Fields[method];
						if (f == null)
						{
							ReportDefn owner = idLookup.Context?.OwnerReport ?? inAggregateDataSet.OwnerReport;
							owner?.rl?.LogError(4, MissingFieldMessage(idLookup, method));
							f = inAggregateDataSet.Fields != null
								? inAggregateDataSet.Fields.AddMissingField(method)
								: new Field(owner, idLookup.Context, method);
						}
					}
					else
					{
						f = idLookup.LookupField(method);
						if (f == null)
						{
							if (!idLookup.InDataRegion && idLookup.ImplicitDataSet == null)
								throw new ParserException(string.Format(Strings.Parser_ErrorP_FieldNotFound, method));
							ReportDefn owner = idLookup.Context?.OwnerReport;
							owner?.rl?.LogError(4, MissingFieldMessage(idLookup, method));
							Fields fields = idLookup.ContextDataSet?.Fields ?? idLookup.ImplicitDataSet?.Fields;
							f = fields != null
								? fields.AddMissingField(method)
								: new Field(owner, idLookup.Context, method);
						}
					}

					thirdPart = NormalizeMemberRef(thirdPart);
					if (thirdPart == null || thirdPart == "Value")
					{
						result = new FunctionField(f);
						// Outside any data region, a bare field is the one dataset's first row's.
						if (!_InAggregate && inAggregateDataSet == null && idLookup.ImplicitDataSet != null)
							result = new FunctionAggrFirst(_DataCache, result, idLookup.ImplicitDataSet);
					}
					else if (thirdPart == "IsMissing")
					{
						result = new FunctionFieldIsMissing(f);
					}
					else
						throw new ParserException(string.Format(Strings.Parser_ErrorP_FieldSupportsValueAndIsMissing, method));
					return (true, result);
                case "parameters":  // see ResolveParametersMethod for resolution of MultiValue parameter function reference
					ReportParameter p = idLookup.LookupParameter(method);
					if (p == null)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_ParameterNotFound, method));
                    thirdPart = NormalizeMemberRef(thirdPart);
                    // Parameters!X.Count, Parameters!X.Value.Count and Parameters!X.Label.Count
                    // all mean the multi-value count; the bare form is what Report Builder emits.
                    bool wantCount = false;
                    if (thirdPart == "Count")
                    {
                        wantCount = true;
                        thirdPart = "Value";
                    }
                    int ci = thirdPart == null? -1: thirdPart.IndexOf(".Count");
                    if (ci > 0)
                    {
                        wantCount = true;
                        thirdPart = thirdPart.Substring(0, ci);
                    }
                    FunctionReportParameter r;
					if (thirdPart == null || thirdPart == "Value")
						r = new FunctionReportParameter(p);
					else if (thirdPart == "Label")
						r = new FunctionReportParameterLabel(p);
					else
						throw new ParserException(string.Format(Strings.Parser_ErrorP_ParameterSupportsValueAndLabel, method));
                    if (wantCount)
                        r.SetParameterMethod("Count", null);
                    
                    result = r;
                    return (true, result);
				case "me":
					if (curToken.Type == TokenTypes.LPAREN || !string.Equals(method, "Value", StringComparison.OrdinalIgnoreCase) || thirdPart != null)
						throw new ParserException("Me supports only the Value property.");
					Textbox me = null;
					for (ReportLink rl = idLookup.Context; rl != null; rl = rl.Parent)
					{
						if (rl is Textbox tb)
						{
							me = tb;
							break;
						}
					}
					if (me == null)
						throw new ParserException("Me.Value is only available inside a report item.");
						result = new FunctionTextbox(me, idLookup.ExpressionName, true);
					return (true, result);
				case "reportitems":
					Textbox t = idLookup.LookupReportItem(method);
					if (t == null)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_ItemNotFound, method));
					thirdPart = NormalizeMemberRef(thirdPart);
					if (thirdPart != null && thirdPart != "Value")
						throw new ParserException(string.Format(Strings.Parser_ErrorP_ItemSupportsValue, method));
					result = new FunctionTextbox(t, idLookup.ExpressionName);	
					return (true, result);
				case "globals":
					// Globals!RenderFormat.Name (RDL 2008+): the active output format,
					// commonly used to toggle export-only columns.
					if (string.Equals(method, "RenderFormat", StringComparison.OrdinalIgnoreCase)
						&& (thirdPart == null || string.Equals(thirdPart, "Name", StringComparison.OrdinalIgnoreCase)))
					{
						result = new FunctionRenderFormatName();
						return (true, result);
					}
					e = idLookup.LookupGlobal(method);
					if (e == null)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_GlobalsNotFound, method));
					result = e;
					return (true, result);
				case "datasets":	// DataSets!Name.CommandText
					result = DataSetCommandText(method, thirdPart);
					return (true, result);
				case "variables":	// RDL 2008+: a report or group variable
					Variable v = idLookup.LookupVariable(method);
					if (v == null)
						throw new ParserException(string.Format("Variable '{0}' not found.", method));
					thirdPart = NormalizeMemberRef(thirdPart);
					if (thirdPart != null && thirdPart != "Value")
						throw new ParserException(string.Format("Variable '{0}' supports only the Value property.", method));
					result = new FunctionVariable(v);
					return (true, result);
				case "user":
					e = idLookup.LookupUser(method);
					if (e == null)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_UserVarNotFound, method));
					result = e;
					return (true, result);
				case "recursive":	// Only valid for some aggregate functions
					result = new IdentifierKey(IdentifierKeyEnum.Recursive);
					return (true, result);
				case "simple":		// Only valid for some aggregate functions
					result = new IdentifierKey(IdentifierKeyEnum.Simple);
					return (true, result);
				default:
					var (dateSource, dateMember) = SplitDateSource(fullname);
					if (dateSource != null)
					{	// Now, Today, DateTime.Now, ... and a property of one: Today.Year
						result = dateMember == null ? dateSource : DateMemberCall(dateSource, dateMember, Array.Empty<IExpr>(), true);
						if (result != null)
							return (true, result);
					}
					IExpr wellKnown = ResolveWellKnownConstant(fullname);
					if (wellKnown != null)
						return (true, wellKnown);
					if (!bOnePart)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_UnknownIdentifer, fullname));

					switch (method.ToLower())		// lexer should probably mark these
					{
						case "true":
						case "false":
							result = new ConstantBoolean(method.ToLower());
							break;
						default:
							// vbCrLf and its like, or usually an enum that will be used in an aggregate
							result = VbTextConstant(method) ?? new Identifier(method);
							break;
					}
					return (true, result);
			}

			// We've got an function reference
			curToken = tokens.Extract();		// get rid of '('

			// Got a function now obtain the arguments
			int argCount=0;
			
			bool isAggregate = IsAggregate(method, bOnePart);
			bool isLookupFunction = bOnePart && IsLookupFunction(method);
			if (_NoAggregate && isAggregate && method.ToLowerInvariant() != "rownumber")
				throw new ParserException(string.Format(Strings.Parser_ErrorP_AggregateCannotUsedWithinGrouping, method));
			bool aggregateBefore = _InAggregate;
			DataSetDefn aggregateDataSetBefore = inAggregateDataSet;
			if (isAggregate)
				_InAggregate = true;
			if (isAggregate)
			{
				int level = 0;
				bool nextScope = false;
				Token scopeToken = null;
				// RunningValue's signature is RunningValue(expression, aggregateFunction, scope),
				// so its scope is the third argument (after the second top-level comma) rather
				// than the second argument used by the other aggregate functions. The scope of
				// a RunningValue is also typically a grouping name, not a DataSet name.
				bool isRunningValue = method.ToLower() == "runningvalue";
				int commasBeforeScope = isRunningValue ? 2 : 1;
				int commaCount = 0;
				// The first token after '(' is already in curToken, not in the stream. A
				// zero-argument aggregate — IIf(CountRows() = 0, a, b) — otherwise scans past
				// its own closing paren and captures the enclosing call's next argument as
				// its scope; an opening paren in curToken likewise needs its level counted.
				if (curToken.Type == TokenTypes.RPAREN)
					level = -1;
				else if (curToken.Type == TokenTypes.LPAREN)
					level++;
				if (level >= 0)
				foreach(Token tok in tokens)
				{
					if(nextScope)
					{
						scopeToken = tok;
						break;
					}

					if(level == 0 && tok.Type == TokenTypes.COMMA)
					{
						commaCount++;
						if (commaCount < commasBeforeScope)
							continue;
						nextScope = true;
						continue;
					}
					if (tok.Type == TokenTypes.RPAREN)
					{
						level--;
						// The aggregate's own closing paren. A scope argument can only appear
						// inside the call, so the scan has to stop here: left unbounded it ran
						// on into the enclosing expression and took whatever followed *its*
						// next comma as this aggregate's scope. An aggregate with no arguments
						// inside a conditional -- IIf(RowNumber() = CountRows(), a, b) -- then
						// reported "a function's scope must be a constant".
						if (level < 0)
							break;
					}
					if (tok.Type == TokenTypes.LPAREN)
						level++;
				}

				if (scopeToken != null)
				{
					if (scopeToken.Type == TokenTypes.QUOTE)
					{
						// A quoted scope names a DataSet; capture it so field references inside
						// the aggregate resolve against that DataSet. It may also name a grouping
						// or a data region, as RDL allows -- Sum(Fields!Amount.Value, "Country") in a
						// city's footer is the country's total -- and then the fields resolve as they
						// would with no scope; ResolveAggrScope finds the grouping. Only a name that
						// is none of these is an error.
						DataSetDefn scopedDataSet = this.idLookup.ScopeDataSet(scopeToken.Value);
						if (scopedDataSet != null)
							inAggregateDataSet = scopedDataSet;
						else if (!isRunningValue && this.idLookup.LookupScope(scopeToken.Value) == null)
							throw new ParserException(string.Format(Strings.Parser_ErrorP_ScopeNotKnownDataSet, scopeToken.Value));
					}
					else if (!isRunningValue)
					{
						throw new ParserException(string.Format(Strings.Parser_ErrorP_ScopeMustConstant, scopeToken.Value));
					}
					// For RunningValue a non-quoted scope is a grouping name; it is resolved
					// later in ResolveAggrScope, so no DataSet capture is required here.
				}
			}

			// Lookup/LookupSet/MultiLookup's 2nd (destination) and 3rd (result) arguments
			// are Fields! references that must bind to the target DataSet -- their 4th and
			// last argument, a constant -- rather than the current scope. That DataSet has
			// to be known before any argument is parsed, so it is resolved by scanning
			// ahead now, the same way RunningValue's scope is found above.
			DataSetDefn lookupDataSet = isLookupFunction ? ResolveLookupDataSet(method) : null;

            List<IExpr> largs = new List<IExpr>();
			while(true)
			{
				if (curToken.Type == TokenTypes.RPAREN)
				{	// We've got our function
					curToken = tokens.Extract();
					break;
				}
				if (argCount == 0)
				{
					// don't need to do anything
				}
				else if (curToken.Type == TokenTypes.COMMA)
				{
					curToken = tokens.Extract();
				}
				else
					throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfoWithValue(curToken));

				bool scopeToLookupDataSet = isLookupFunction && (argCount == 1 || argCount == 2);
				DataSetDefn savedAggregateDataSet = inAggregateDataSet;
				if (scopeToLookupDataSet)
					inAggregateDataSet = lookupDataSet;

				e = await MatchExprAndOr().ConfigureAwait(false);

				if (scopeToLookupDataSet)
					inAggregateDataSet = savedAggregateDataSet;

				if (e == null)
					throw new ParserException(Strings.Parser_ErrorP_ExpectingComma + GetLocationInfoWithValue(curToken));

				largs.Add(e);
				argCount++;
			}
			inAggregateDataSet = aggregateDataSetBefore;
			_InAggregate = aggregateBefore;

            IExpr[] args = largs.ToArray();

			object scope;
			bool bSimple;
			if (!bOnePart)				
            {
                result = (string.Equals(firstPart, "Parameters", StringComparison.InvariantCultureIgnoreCase))?
                    ResolveParametersMethod(method, thirdPart, args):
                    ResolveMethodCall(fullname, args);	// throw exception when fails
            }
			else switch(method.ToLower())
			{
				case "ctype":	// VB conversion operator; second operand is a type, not a value
					if (args.Length != 2)
						throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
					result = ResolveCType(args[0], args[1]);
					break;
				case "if":		// VB.NET ternary If(cond, a, b): same shape as IIF
				case "iif":
					if (args.Length != 3)
						throw new ParserException(Strings.Parser_ErrorP_iff_function_requires_3_arguments + GetLocationInfo(curToken));
//  We allow any type for the first argument; it will get converted to boolean at runtime
//					if (args[0].GetTypeCode() != TypeCode.Boolean)
//						throw new ParserException("First argument to iif function must be boolean." + GetLocationInfo(curToken));
					result = new FunctionIif(args[0], args[1], args[2]);
					break;
				case "choose":
					if (args.Length <= 2)
						throw new ParserException(Strings.Parser_ErrorP_ChooseRequires2Arguments + GetLocationInfo(curToken));
					switch (args[0].GetTypeCode())
					{
						case TypeCode.Double:
						case TypeCode.Single:
						case TypeCode.Int32:
						case TypeCode.Decimal:
						case TypeCode.Int16:
						case TypeCode.Int64:
                        case TypeCode.UInt16:
                        case TypeCode.UInt32:
                        case TypeCode.UInt64:
                        case TypeCode.Object:
							break;
						default:
							throw new ParserException(Strings.Parser_ErrorP_ChooseFirstArgumentMustNumeric + GetLocationInfo(curToken));
					}
					result = new FunctionChoose(args);
					break;
				case "switch":
					if (args.Length <= 2)
						throw new ParserException(Strings.Parser_ErrorP_SwitchRequires2Arguments + GetLocationInfo(curToken));
				    if (args.Length % 2 != 0)
						throw new ParserException(Strings.Parser_ErrorP_SwitchMustEvenArguments + GetLocationInfo(curToken));
					for (int i=0; i < args.Length; i = i+2)
					{
						if (args[i].GetTypeCode() != TypeCode.Boolean)
							throw new ParserException(Strings.Parser_ErrorP_SwitchMustBoolean + GetLocationInfo(curToken));
					}
					result = new FunctionSwitch(args);
					break;
				case "htmlencode":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
					result = new FunctionHtmlEncode(args[0]);
					break;
				case "htmlencodeplain":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
					result = new FunctionHtmlEncode(args[0], true, true);
					break;
				case "htmlencodeplainmid":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
					result = new FunctionHtmlEncode(args[0], true, false);
					break;
				case "htmlencodeplainafter":
					if (args.Length != 2)
						throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
					result = new FunctionHtmlEncode(args[1], args[0]);
					break;
					case "cssfontweight":
						if (args.Length != 1)
							throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
						result = new FunctionCssFontWeight(args[0]);
						break;
					case "csscolor":
					case "cssfontfamily":
					case "cssfontsize":
					case "csstextdecoration":
						if (args.Length != 1)
							throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
						int cssKind = firstPart.ToLowerInvariant() == "cssfontfamily" ? 0
							: firstPart.ToLowerInvariant() == "cssfontsize" ? 1
							: firstPart.ToLowerInvariant() == "csscolor" ? 2 : 3;
						result = new FunctionCssValue(cssKind, args[0]);
						break;
					case "htmlmarkupseq":
						if (args.Length < 2 || args.Length % 2 != 0)
							throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
						result = new FunctionHtmlMarkup(args);
						break;
					case "runonce":
						if (args.Length != 2)
							throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));
						result = new FunctionRunOnce(idLookup.Context as Textbox, args[0], args[1]);
						break;
					case "format":
						if (args.Length > 3 || args.Length < 1)
							throw new ParserException(Strings.Parser_ErrorP_FormatRequires2Arguments + GetLocationInfo(curToken));
						if (args.Length == 1)
						{
							result = new FunctionFormat(args[0], new ConstantString(""));
						}
						else
						{
							if (args[1].GetTypeCode() != TypeCode.String)
								throw new ParserException(Strings.Parser_ErrorP_SecondMustString + GetLocationInfo(curToken));
							result = new FunctionFormat(args[0], args[1], args.Length > 2 ? args[2] : null);
						}
						break;

				case "fields":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_FieldsRequires1Argument + GetLocationInfo(curToken));
					result = new FunctionFieldCollection(idLookup.Fields, args[0]);
                    if (curToken.Type == TokenTypes.DOT)
                    {	// user placed "."                  TODO: generalize this code
                        curToken = tokens.Extract();                // skip past dot operator
                        if (curToken.Type == TokenTypes.IDENTIFIER && curToken.Value.ToLowerInvariant() == "value")
                            curToken = tokens.Extract();            // only support "value" property for now
                        else
							throw new ParserException(string.Format(Strings.Parser_ErrorP_UnknownProperty, curToken.Value, "Fields") + GetLocationInfo(curToken));
                    }
                    break;
				case "parameters":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_ParametersRequires1Argument + GetLocationInfo(curToken));
					result = new FunctionParameterCollection(idLookup.Parameters, args[0]);
                    if (curToken.Type == TokenTypes.DOT)
                    {	// user placed "." 
                        curToken = tokens.Extract();                // skip past dot operator
                        if (curToken.Type == TokenTypes.IDENTIFIER && curToken.Value.ToLowerInvariant() == "value")
                            curToken = tokens.Extract();            // only support "value" property for now
                        else
                            throw new ParserException((string.Format(Strings.Parser_ErrorP_UnknownProperty, curToken.Value, "Parameters") + GetLocationInfo(curToken)));
                    }
                    break;
				case "reportitems":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_ReportItemsRequires1Argument + GetLocationInfo(curToken));
					result = new FunctionReportItemCollection(idLookup.ReportItems, args[0]);
                    if (curToken.Type == TokenTypes.DOT)
                    {	// user placed "." 
                        curToken = tokens.Extract();                // skip past dot operator
                        if (curToken.Type == TokenTypes.IDENTIFIER && curToken.Value.ToLowerInvariant() == "value")
                            curToken = tokens.Extract();            // only support "value" property for now
                        else
                            throw new ParserException((string.Format(Strings.Parser_ErrorP_UnknownProperty, curToken.Value, "ReportItems") + GetLocationInfo(curToken)));
                    }
                    break;
				case "datasets":	// DataSets("Name").CommandText
				{
					if (args.Length != 1 || !await args[0].IsConstant().ConfigureAwait(false) || args[0].GetTypeCode() != TypeCode.String)
						throw new ParserException("DataSets requires the name of a dataset, as a string." + GetLocationInfo(curToken));
					string property = null;
					if (curToken.Type == TokenTypes.DOT)
					{
						curToken = tokens.Extract();
						if (curToken.Type != TokenTypes.IDENTIFIER)
							throw new ParserException("DataSets(...) needs a property, such as CommandText." + GetLocationInfo(curToken));
						property = curToken.Value;
						curToken = tokens.Extract();
					}
					result = DataSetCommandText(await args[0].EvaluateString(null, null).ConfigureAwait(false), property);
					break;
				}
				case "globals":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_GlobalsRequires1Argument + GetLocationInfo(curToken));
					result = new FunctionGlobalCollection(idLookup.Globals, args[0]);
					break;
				case "user":
					if (args.Length != 1)
						throw new ParserException(Strings.Parser_ErrorP_UserRequires1Argument + GetLocationInfo(curToken));
					result = new FunctionUserCollection(idLookup.User, args[0]);
					break;
				case "sum":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrSum aggrFS = new FunctionAggrSum(_DataCache, args[0], scope);
					aggrFS.LevelCheck = bSimple;
					result = aggrFS;
					break;
				case "avg":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrAvg aggrFA = new FunctionAggrAvg(_DataCache, args[0], scope);
					aggrFA.LevelCheck = bSimple;
					result = aggrFA;
					break;
				case "min":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrMin aggrFMin = new FunctionAggrMin(_DataCache, args[0], scope);
					aggrFMin.LevelCheck = bSimple;
					result = aggrFMin;
					break;
				case "max":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrMax aggrFMax = new FunctionAggrMax(_DataCache, args[0], scope);
					aggrFMax.LevelCheck = bSimple;
					result = aggrFMax;
					break;
				case "first":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					result = new FunctionAggrFirst(_DataCache, args[0], scope);
					break;
				case "last":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					result = new FunctionAggrLast(_DataCache, args[0], scope);
					break;
				case "next":
					(scope, bSimple) = await ResolveAggrScope(args, 2).ConfigureAwait(false);
					result = new FunctionAggrNext(_DataCache, args[0], scope);
					break;
				case "previous":
				    (scope, bSimple) = await ResolveAggrScope(args, 2).ConfigureAwait(false);
					result = new FunctionAggrPrevious(_DataCache, args[0], scope);
					break;
				case "level":
					(scope, bSimple) = await ResolveAggrScope(args, 1).ConfigureAwait(false);
					result = new FunctionAggrLevel(scope);
					break;
				case "inscope":
					(scope, bSimple) = await ResolveAggrScope(args, 1).ConfigureAwait(false);
					result = new FunctionInScope(scope, idLookup);
					break;
                case "aggregate":
                    (scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
                    FunctionAggrArray aggr = new FunctionAggrArray(_DataCache, args[0], scope);
                    aggr.LevelCheck = bSimple;
                    result = aggr;
                    break;
                case "count":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrCount aggrFC = new FunctionAggrCount(_DataCache, args[0], scope);
					aggrFC.LevelCheck = bSimple;
					result = aggrFC;
					break;
				case "countrows":
					(scope, bSimple) = await ResolveAggrScope(args, 1, detailRow: true).ConfigureAwait(false);
					FunctionAggrCountRows aggrFCR = new FunctionAggrCountRows(scope);
					aggrFCR.LevelCheck = bSimple;
					result = aggrFCR;
					break;
                case "countdistinct":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrCountDistinct aggrFCD = new FunctionAggrCountDistinct(_DataCache, args[0], scope);
					aggrFCD.LevelCheck = bSimple;
					result = aggrFCD;
					break;
				case "rownumber":
					(scope, bSimple) = await ResolveAggrScope(args, 1).ConfigureAwait(false);
					if (_NoAggregate)
					{
						bool scopeAllowed = scope == null
							|| scope is DataSetDefn
							|| scope is DataRegion
							|| (scope is Grouping scopedGroup && !ReferenceEquals(scopedGroup, idLookup.LookupGrouping()));
						if (!scopeAllowed)
							throw new ParserException(string.Format(Strings.Parser_ErrorP_AggregateCannotUsedWithinGrouping, method));
					}
					result = new FunctionAggrRowNumber(_DataCache, RunningScope(scope));
					break;
				case "runningvalue":
					if (args.Length < 2 || args.Length > 3)
						throw new ParserException(Strings.Parser_ErrorP_RunningValue_takes_2_or_3_arguments + GetLocationInfo(curToken));
					string aggrFunc = await args[1].EvaluateString(null, null).ConfigureAwait(false);
					if (aggrFunc == null)
						throw new ParserException(Strings.Parser_ErrorP_RunningValueArgumentInvalid + GetLocationInfo(curToken));
					(scope, bSimple) = await ResolveAggrScope(args, 3).ConfigureAwait(false);
					scope = RunningScope(scope);
					switch(aggrFunc.ToLower())
					{
						case "sum":
							result = new FunctionAggrRvSum(_DataCache, args[0], scope);
							break;
						case "avg":
							result = new FunctionAggrRvAvg(_DataCache, args[0], scope);
							break;
						case "count":
							result = new FunctionAggrRvCount(_DataCache, args[0], scope);
							break;
						case "countdistinct":
							result = new FunctionAggrRvCountDistinct(_DataCache, args[0], scope);
							break;
						case "max":
							result = new FunctionAggrRvMax(_DataCache, args[0], scope);
							break;
						case "min":
							result = new FunctionAggrRvMin(_DataCache, args[0], scope);
							break;
						case "stdev":
							result = new FunctionAggrRvStdev(_DataCache, args[0], scope);
							break;
						case "stdevp":
							result = new FunctionAggrRvStdevp(_DataCache, args[0], scope);
							break;
						case "var":
							result = new FunctionAggrRvVar(_DataCache, args[0], scope);
							break;
						case "varp":
							result = new FunctionAggrRvVarp(_DataCache, args[0], scope);
							break;
						case "aggregate":
							// The values so far, in order, as Aggregate gives them all.
							result = new FunctionAggrRvArray(_DataCache, args[0], scope);
							break;
						default:
							throw new ParserException(string.Format(Strings.Parser_ErrorP_RunningValueNotSupported, aggrFunc) + GetLocationInfo(curToken));
					}
					break;
				case "stdev":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrStdev aggrSDev = new FunctionAggrStdev(_DataCache, args[0], scope);
					aggrSDev.LevelCheck = bSimple;
					result = aggrSDev;
					break;
				case "stdevp":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrStdevp aggrSDevP = new FunctionAggrStdevp(_DataCache, args[0], scope);
					aggrSDevP.LevelCheck = bSimple;
					result = aggrSDevP;
					break;
				case "var":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrVar aggrVar = new FunctionAggrVar(_DataCache, args[0], scope);
					aggrVar.LevelCheck = bSimple;
					result = aggrVar;
					break;
				case "varp":
					(scope, bSimple) = await ResolveAggrScope(args, 2, detailRow: true).ConfigureAwait(false);
					FunctionAggrVarp aggrVarP = new FunctionAggrVarp(_DataCache, args[0], scope);
					aggrVarP.LevelCheck = bSimple;
					result = aggrVarP;
					break;
				case "lookup":
					if (args.Length != 4)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_LookupRequires4Arguments, "Lookup") + GetLocationInfo(curToken));
					result = new FunctionLookup(args[0], args[1], args[2], lookupDataSet);
					break;
				case "lookupset":
					if (args.Length != 4)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_LookupRequires4Arguments, "LookupSet") + GetLocationInfo(curToken));
					result = new FunctionLookupSet(args[0], args[1], args[2], lookupDataSet);
					break;
				case "multilookup":
					if (args.Length != 4)
						throw new ParserException(string.Format(Strings.Parser_ErrorP_LookupRequires4Arguments, "MultiLookup") + GetLocationInfo(curToken));
					result = new FunctionMultiLookup(args[0], args[1], args[2], lookupDataSet);
					break;
				default:
					result = ResolveMethodCall(fullname, args);		// through exception when fails
					break;
			}

			return (true, result);
		}

		private bool IsAggregate(string method, bool onePart)
		{
			if (!onePart)
				return false;
			bool rc;
			switch(method.ToLower())
			{	// this needs to include all aggregate functions
				case "sum":
				case "avg":
				case "min":
				case "max":
				case "first":
				case "last":
				case "next":
				case "previous":
                case "aggregate":
				case "count":
				case "countrows":
				case "countdistinct":
				case "stdev":
				case "stdevp":
				case "var":
				case "varp":
				case "rownumber":
				case "runningvalue":
					rc = true;
					break;
				default:
					rc = false;
					break;
			}
			return rc;
		}

		private static bool IsLookupFunction(string method)
		{
			switch (method.ToLowerInvariant())
			{
				case "lookup":
				case "lookupset":
				case "multilookup":
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// Lookup/LookupSet/MultiLookup all take the target DataSet's name as their 4th
		/// and last argument -- a constant, like an aggregate's scope. Scans ahead for it
		/// using the same comma/paren-depth tracking RunningValue's scope lookup uses
		/// (see the _InAggregate block above): curToken already holds the first token of
		/// the first argument, and the scan only peeks at `tokens`, it does not consume
		/// them, so the normal argument-parsing loop runs over the same tokens afterwards.
		/// </summary>
		private DataSetDefn ResolveLookupDataSet(string method)
		{
			const int commasBeforeDataSet = 3;		// source, destination, result, <dataset>
			int level = 0;
			bool nextIsDataSet = false;
			Token dataSetToken = null;
			int commaCount = 0;

			if (curToken.Type == TokenTypes.RPAREN)
				level = -1;
			else if (curToken.Type == TokenTypes.LPAREN)
				level++;

			if (level >= 0)
			foreach (Token tok in tokens)
			{
				if (nextIsDataSet)
				{
					dataSetToken = tok;
					break;
				}

				if (level == 0 && tok.Type == TokenTypes.COMMA)
				{
					commaCount++;
					if (commaCount < commasBeforeDataSet)
						continue;
					nextIsDataSet = true;
					continue;
				}
				if (tok.Type == TokenTypes.RPAREN)
				{
					level--;
					if (level < 0)
						break;
				}
				if (tok.Type == TokenTypes.LPAREN)
					level++;
			}

			if (dataSetToken == null)
				throw new ParserException(string.Format(Strings.Parser_ErrorP_LookupRequires4Arguments, method) + GetLocationInfo(curToken));
			if (dataSetToken.Type != TokenTypes.QUOTE)
				throw new ParserException(string.Format(Strings.Parser_ErrorP_ScopeMustConstant, method) + GetLocationInfo(curToken));

			DataSetDefn ds = idLookup.ScopeDataSet(dataSetToken.Value);
			if (ds == null)
				throw new ParserException(string.Format(Strings.Parser_ErrorP_ScopeNotKnownDataSet, dataSetToken.Value));

			return ds;
		}

		// The scope of a function that finds the current row in its scope, RowNumber or RunningValue.
		// A dataset's name, in a table or list over that dataset, stands for the rows the region runs:
		// copies of the dataset's, filtered and sorted, so the current row is not among the dataset's
		// own (#768). No scope is the current row's own rows.
		private object RunningScope(object scope)
		{
			return scope is DataSetDefn ds && ReferenceEquals(ds, idLookup.ContextDataSet) && !idLookup.ContextIsChart ? null : scope;
		}

		private async Task<(object scope, bool bSimple)> ResolveAggrScope(IExpr[] args, int indexOfScope, bool detailRow = false)
		{
			object scope;
			
			bool bSimple = true;

            if (args.Length == 0 && indexOfScope > 1)
                throw new ParserException(Strings.Parser_ErrorP_AggregateMust1Argument);

			if (args.Length >= indexOfScope)
			{
				string n = await args[indexOfScope-1].EvaluateString(null, null).ConfigureAwait(false);

				scope = idLookup.LookupScope(n);

				// A page header/footer has no row context, so grouping scopes are meaningless
				// there — but a scope naming a dataset aggregates over that dataset's rows,
				// independent of the page, which is what RDL 2008+ page headers routinely do
				// (e.g. =First(Fields!X.Value, "SomeDataSet") for a report-wide caption).
				if (idLookup.IsPageScope && scope is not DataSetDefn)
					throw new ParserException(string.Format(Strings.Parser_ErrorP_ScopeNotSpecifiedInHeaderOrFooter,n));

				if (scope == null)
				{
					Identifier ie = args[indexOfScope-1] as Identifier;
					if (ie == null || ie.IsNothing == false)	// check for "nothing" identifier
						throw new ParserException(string.Format(Strings.Parser_ErrorP_ScopeNotKnownGrouping,n));
				}

				if (args.Length > indexOfScope)	// has recursive/simple been specified
				{
					IdentifierKey k = args[indexOfScope] as IdentifierKey;
					if (k == null)
						throw new ParserException(Strings.Parser_ErrorP_ScopeIdentifer + GetLocationInfo(curToken));
					if (k.Value == IdentifierKeyEnum.Recursive)
						bSimple = false;
				}
			}
			else if (idLookup.IsPageScope)
			{
				scope = "pghf";	// indicates page header or footer
			}
			else
			{
				scope = idLookup.LookupGrouping();
				if (scope == null)
				{
					scope = idLookup.LookupMatrix();
					// Outside any group of a table (its header or footer) the scope is the table's
					// own rows: after its filters, and in a list or a table group just the rows of the
					// current instance (#601). The dataset would be all of its rows.
					if (scope == null)
						scope = idLookup.ContextRegion;
					if (scope == null)
						scope = idLookup.ScopeDataSet(null);
				}
			}

			if (detailRow && args.Length < indexOfScope && !idLookup.IsPageScope && idLookup.Rdl2008OrLater && InDetailRow())
				scope = DetailRowScope.Instance;

			return (scope, bSimple);
		}

		// Whether the expression sits in a detail row: the details of a table, or an entry of a
		// List that has no Grouping (which runs one entry per data row). An aggregate there with
		// no scope is over the row alone; the table's groups and its headers/footers keep
		// aggregating over their scope.
		private bool InDetailRow()
		{
			if (idLookup.InTableDetails && idLookup.LookupGrouping() == null)
				return true;
			ReportLink below = null;
			for (ReportLink rl = idLookup.Context; rl != null; below = rl, rl = rl.Parent)
			{
				if (rl is DataRegion)
					return rl is List list && list.Grouping == null && !(below is Visibility);
			}
			return false;
		}

        private IExpr ResolveParametersMethod(string pname, string vf, IExpr[] args)
        {
            FunctionReportParameter result;

            ReportParameter p = idLookup.LookupParameter(pname);
            if (p == null)
                throw new ParserException(string.Format(Strings.Parser_ErrorP_ParameterNotFound, pname));

            string arrayMethod;
            int posBreak = vf.IndexOf('.');
            if (posBreak > 0)
            {
                arrayMethod = vf.Substring(posBreak + 1);	// rest of expression
                vf = vf.Substring(0, posBreak);
            }
            else
                arrayMethod = null;

            if (vf == null || string.Equals(vf, "Value", StringComparison.OrdinalIgnoreCase))
                result = new FunctionReportParameter(p);
            else if (string.Equals(vf, "Label", StringComparison.OrdinalIgnoreCase))
                result = new FunctionReportParameterLabel(p);
            else
                throw new ParserException(string.Format(Strings.Parser_ErrorP_ParameterSupportsValueAndLabel, pname));

            // Parameters!X.Value.ToString() is a no-op accessor, not a multi-value method.
            if (string.Equals(arrayMethod, "ToString", StringComparison.OrdinalIgnoreCase)
                && (args == null || args.Length == 0))
                return result;

            result.SetParameterMethod(arrayMethod, args);

            return result;
        }

		/// <summary>
		/// Multi-part identifiers that are really well-known constants: framework and VB
		/// constants plus the VB enum values Report Builder writes into date functions.
		/// Returns null when the name is not recognised.
		/// </summary>
		/// <summary>
		/// DataSets!Name.CommandText and DataSets("Name").CommandText: the query text of a dataset.
		/// RewrittenCommandText is the same here, as the engine does not rewrite queries.
		/// </summary>
		private IExpr DataSetCommandText(string name, string property)
		{
			DataSetDefn ds = idLookup.ScopeDataSet(name);
			if (ds == null)
				throw new ParserException(string.Format("DataSet '{0}' not found.", name));
			if (!string.Equals(property, "CommandText", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(property, "RewrittenCommandText", StringComparison.OrdinalIgnoreCase))
				throw new ParserException(string.Format("DataSets supports only CommandText and RewrittenCommandText, not '{0}'.", property));
			return new FunctionDataSetCommandText(ds);
		}

		private static readonly string[] NowNames = { "now", "datetime.now", "date.now", "system.datetime.now" };
		private static readonly string[] TodayNames = { "today", "datetime.today", "date.today", "system.datetime.today" };

		/// <summary>
		/// VB's Now and Today, called without parentheses as reports write them, also spelt
		/// DateTime.Now and Date.Today; and what follows one (Today.AddDays -> "AddDays").
		/// </summary>
		private static (IExpr Source, string Member) SplitDateSource(string name)
		{
			if (string.IsNullOrEmpty(name))
				return (null, null);
			string key = name.ToLowerInvariant();
			foreach (var (names, function) in new[] { (NowNames, "Now"), (TodayNames, "Today") })
			{
				foreach (string n in names)
				{
					if (key != n && !key.StartsWith(n + ".", StringComparison.Ordinal))
						continue;
					var source = new FunctionSystem(typeof(VBFunctions).FullName, function, Array.Empty<IExpr>(), TypeCode.DateTime);
					return (source, key.Length == n.Length ? null : name.Substring(n.Length + 1));
				}
			}
			return (null, null);
		}

		/// <summary>
		/// A member of a DateTime on Now or Today: the properties Year ... Second, Date, DayOfYear
		/// and DayOfWeek, and the methods AddDays ... AddYears, Subtract and ToString. Null for any other.
		/// </summary>
		private static IExpr DateMemberCall(IExpr date, string member, IExpr[] args, bool property)
		{
			string m = member.ToLowerInvariant();
			string function = property
				? m switch
				{
					"year" => "Year", "month" => "Month", "day" => "Day", "hour" => "Hour", "minute" => "Minute", "second" => "Second",
					"date" => "DateDate", "dayofyear" => "DateDayOfYear", "dayofweek" => "DateDayOfWeek",
					_ => null,
				}
				: m switch
				{
					"adddays" or "addhours" or "addminutes" or "addseconds" or "addmonths" or "addyears" or "subtract" or "tostring" => "Date" + member,
					_ => null,
				};
			if (function == null)
				return null;
			var all = new IExpr[args.Length + 1];
			all[0] = date;
			Array.Copy(args, 0, all, 1, args.Length);
			return VbFunctionCall(function, all);
		}

		/// <summary>A call of a function of VBFunctions; null when none takes these arguments.</summary>
		private static IExpr VbFunctionCall(string function, params IExpr[] args)
		{
			var types = Array.ConvertAll(args, a => XmlUtil.GetTypeFromTypeCode(a.GetTypeCode()));
			MethodInfo mi = XmlUtil.GetMethod(typeof(VBFunctions), function, types);
			if (mi == null)
				return null;
			return new FunctionSystem(typeof(VBFunctions).FullName, mi.Name, args, Type.GetTypeCode(mi.ReturnType));
		}

		private static readonly string[] TimeSpanProperties = { "Days", "Hours", "Minutes", "Seconds", "Milliseconds", "Ticks",
			"TotalDays", "TotalHours", "TotalMinutes", "TotalSeconds", "TotalMilliseconds" };

		/// <summary>Whether an expression gives a TimeSpan: a date less a date, or TimeSpan.FromSeconds and its like.</summary>
		private static bool IsTimeSpan(IExpr expr)
			=> expr is FunctionSystem f && f.Cls == typeof(VBFunctions).FullName
				&& (f.Func.StartsWith("TimeSpanFrom", StringComparison.Ordinal) || f.Func == "DateSubtract" && !IsTimeSpan(f.Args[1]));

		/// <summary>
		/// A property written after a TimeSpan: Now.Subtract(Globals!ExecutionTime).Hours. The lexer reads
		/// "Hours.ToString" as one name; what follows the property is put back. Null when there is none.
		/// </summary>
		private IExpr MatchTimeSpanProperty(IExpr span)
		{
			Token name = tokens.Peek();
			if (name.Type != TokenTypes.IDENTIFIER || !IsTimeSpan(span))
				return null;
			int dot = name.Value.IndexOf('.');
			string property = dot < 0 ? name.Value : name.Value.Substring(0, dot);
			if (!Array.Exists(TimeSpanProperties, p => string.Equals(p, property, StringComparison.OrdinalIgnoreCase)))
				return null;

			tokens.Extract();
			if (dot < 0)
				curToken = tokens.Extract();
			else
			{
				tokens.Push(new Token(name.Value.Substring(dot + 1), name.StartLine, name.StartCol, name.EndLine, name.EndCol, TokenTypes.IDENTIFIER));
				curToken = new Token(".", name.StartLine, name.StartCol, name.EndLine, name.EndCol, TokenTypes.DOT);
			}
			return VbFunctionCall("TimeSpan" + property, span);
		}

		/// <summary>VB's constants for line ends and tabs, written alone or after "Constants."; null for any other name.</summary>
		private static IExpr VbTextConstant(string name) => name.ToLowerInvariant() switch
		{
			"vbcrlf" or "vbnewline" => new ConstantString("\r\n"),
			"vbcr" => new ConstantString("\r"),
			"vblf" => new ConstantString("\n"),
			"vbtab" => new ConstantString("\t"),
			_ => null,
		};

		private static IExpr ResolveWellKnownConstant(string fullname)
		{
			string key = fullname.ToLowerInvariant();

			if (key.StartsWith("firstdayofweek."))
			{	// VB's FirstDayOfWeek, as Weekday and DateDiff take it
				switch (key.Substring("firstdayofweek.".Length))
				{
					case "system": return new ConstantInteger(0);
					case "sunday": return new ConstantInteger(1);
					case "monday": return new ConstantInteger(2);
					case "tuesday": return new ConstantInteger(3);
					case "wednesday": return new ConstantInteger(4);
					case "thursday": return new ConstantInteger(5);
					case "friday": return new ConstantInteger(6);
					case "saturday": return new ConstantInteger(7);
				}
				return null;
			}

			if (key.StartsWith("firstweekofyear."))
			{
				switch (key.Substring("firstweekofyear.".Length))
				{
					case "system": return new ConstantInteger(0);
					case "jan1": return new ConstantInteger(1);
					case "firstfourdays": return new ConstantInteger(2);
					case "firstfullweek": return new ConstantInteger(3);
				}
				return null;
			}

			if (key == "environment.newline" || key == "system.environment.newline")
				return new ConstantString(Environment.NewLine);

			if (key.StartsWith("microsoft.visualbasic.constants.") || key.StartsWith("constants."))
				return VbTextConstant(key.Substring(key.LastIndexOf('.') + 1));

			if (key == "vbcrlf" || key == "vbnewline" || key == "vbcr" || key == "vblf" || key == "vbtab"
				|| key == "vbpropercase" || key == "vbuppercase" || key == "vblowercase")
			{
				switch (key)
				{
					case "vbcrlf":
					case "vbnewline": return new ConstantString("\r\n");
					case "vbcr": return new ConstantString("\r");
					case "vblf": return new ConstantString("\n");
					case "vbtab": return new ConstantString("\t");
					case "vbpropercase": return new ConstantInteger(3);
					case "vbuppercase": return new ConstantInteger(1);
					case "vblowercase": return new ConstantInteger(2);
				}
				return null;
			}

			if (key.StartsWith("dateformat."))
			{
				switch (key.Substring("dateformat.".Length))
				{
					case "generaldate": return new ConstantInteger(0);
					case "longdate": return new ConstantInteger(1);
					case "shortdate": return new ConstantInteger(2);
					case "longtime": return new ConstantInteger(3);
					case "shorttime": return new ConstantInteger(4);
				}
				return null;
			}

			if (key.StartsWith("dateinterval."))
			{
				// The interval codes DateDiff/DatePart accept, per VB semantics.
				switch (key.Substring("dateinterval.".Length))
				{
					case "year": return new ConstantString("yyyy");
					case "quarter": return new ConstantString("q");
					case "month": return new ConstantString("m");
					case "dayofyear": return new ConstantString("y");
					case "day": return new ConstantString("d");
					case "weekofyear": return new ConstantString("ww");
					case "weekday": return new ConstantString("w");
					case "hour": return new ConstantString("h");
					case "minute": return new ConstantString("n");
					case "second": return new ConstantString("s");
				}
				return null;
			}

			return null;
		}

		/// <summary>
		/// Canonicalises a Fields!/Parameters!/ReportItems! member reference: property names
		/// are case-insensitive in SSRS, and no-op accessor suffixes that CLR-fluent report
		/// authors write (.ToString(), .DateTime) reduce to the value itself.
		/// <para>
		/// .ToLocalTime() is deliberately not in that list. It is not a no-op -- dropping it
		/// would show a UTC value as UTC while the report asked for local time -- and it
		/// cannot simply be honoured either, because DateTime.ToLocalTime treats an
		/// Unspecified Kind as UTC, which is how an ordinary SQL Server datetime arrives. So
		/// it stays a parse error rather than becoming a silent hour's difference either way.
		/// </para>
		/// </summary>
		private static string NormalizeMemberRef(string part)
		{
			if (part == null)
				return null;

			foreach (string suffix in new[] { ".ToString()", ".ToString", ".DateTime" })
			{
				if (part.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
				{
					part = part.Substring(0, part.Length - suffix.Length);
					break;
				}
			}

			if (string.Equals(part, "Value", StringComparison.OrdinalIgnoreCase)) return "Value";
			if (string.Equals(part, "Label", StringComparison.OrdinalIgnoreCase)) return "Label";
			if (string.Equals(part, "Count", StringComparison.OrdinalIgnoreCase)) return "Count";
			if (string.Equals(part, "IsMissing", StringComparison.OrdinalIgnoreCase)) return "IsMissing";
			if (part.StartsWith("Value.", StringComparison.OrdinalIgnoreCase)) return "Value" + part.Substring(5);
			if (part.StartsWith("Label.", StringComparison.OrdinalIgnoreCase)) return "Label" + part.Substring(5);
			return part;
		}

		/// <summary>
		/// VB's CType(value, Type). Its second operand names a type rather than carrying a
		/// value, so it never resolved as an ordinary function: the parser reached method
		/// lookup with "CType", found nothing on VBFunctions, and reported the function as
		/// unknown. A primitive target maps to the VB conversion of the same name --
		/// CType(x, Integer) is CInt(x) -- and any other target passes the value through,
		/// because the engine carries values as objects and a cast to a reference type
		/// (GUID, in practice) has no run-time work to do before the value is
		/// formatted.
		/// </summary>
		private IExpr ResolveCType(IExpr value, IExpr typeOperand)
		{
			Identifier typeName = typeOperand as Identifier;
			if (typeName == null || typeName.Name == null)
				throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfo(curToken));

			string conversion;
			switch (typeName.Name.ToLowerInvariant())
			{
				case "string":                    conversion = "CStr";   break;
				case "integer":  case "int32":    conversion = "CInt";   break;
				case "short":    case "int16":    conversion = "CInt";   break;
				case "long":     case "int64":    conversion = "CLng";   break;
				case "double":                    conversion = "CDbl";   break;
				case "single":                    conversion = "CSng";   break;
				case "decimal":                   conversion = "CDec";   break;
				case "boolean":                   conversion = "CBool";  break;
				case "date":     case "datetime": conversion = "CDate";  break;
				default:                          conversion = null;     break;
			}

			return conversion == null ? value : ResolveMethodCall(conversion, new IExpr[] { value });
		}

		/// <summary>
		/// The lexer reads Fields!X.Value.ToString() as the one name "Fields!X.Value.ToString" and
		/// a "(", which looks like a method of a class called "Fields!X.Value". When a reference to
		/// a collection ends that way, this returns the reference on its own and puts the suffix
		/// back in the stream for <see cref="MatchPostfixToString"/>; any other name is returned as
		/// it is. ToString with a format argument is left alone, as it is there. Contains, StartsWith
		/// and EndsWith are split off for <see cref="MatchTextTest"/> in the same way, but not from a
		/// multi-value parameter, whose Contains looks for one of its values.
		/// </summary>
		private string SplitOffMethod(Token name)
		{
			string value = name.Value;
			int dot = value.LastIndexOf('.');
			int bang = value.IndexOf('!');

			if (curToken.Type != TokenTypes.LPAREN || tokens.Count == 0 || bang <= 0 || dot < bang)
				return value;

			string method = value.Substring(dot + 1);
			bool toString = string.Equals(method, "ToString", StringComparison.OrdinalIgnoreCase) && tokens.Peek().Type == TokenTypes.RPAREN;
			bool textTest = Array.Exists(TextTests, m => string.Equals(m, method, StringComparison.OrdinalIgnoreCase))
				&& !(value.StartsWith("Parameters!", StringComparison.OrdinalIgnoreCase)
					&& idLookup.LookupParameter(value.Substring(bang + 1).Split('.')[0]) is { MultiValue: true });
			if (!toString && !textTest)
				return value;

			tokens.Push(curToken);		// the "("
			tokens.Push(new Token(method, name.StartLine, name.StartCol, name.EndLine, name.EndCol, TokenTypes.IDENTIFIER));
			curToken = new Token(".", name.StartLine, name.StartCol, name.EndLine, name.EndCol, TokenTypes.DOT);
			return value.Substring(0, dot);
		}

		/// <summary>
		/// ".ToString" or ".ToString()" written after a complete expression, as in
		/// CType(Fields!X.Value, GUID).ToString. NormalizeMemberRef already absorbed the
		/// suffix when it was glued to a Fields!/Parameters! reference, but after a closing
		/// paren the dot was left over and parsing stopped with "end of expression expected".
		/// SSRS accepts it, so it reduces to the string conversion it names. A ToString that
		/// carries a format argument is left alone: that is Format(), not a bare conversion,
		/// and the caller should still see the original error rather than a silent misread.
		/// <para>
		/// After a TimeSpan its properties can be written as well, and there, as after
		/// DateTime.Subtract, ToString takes a format: TimeSpan.FromSeconds(x).ToString("hh\:mm\:ss").
		/// </para>
		/// </summary>
		private async Task<IExpr> MatchPostfixCalls(IExpr expr)
		{
			bool takesFormat = IsTimeSpan(expr) || expr is FunctionSystem { Func: "DateSubtract" };
			while (expr != null)
			{
				if (curToken.Type == TokenTypes.DOT)
				{
					if (tokens.Count == 0)
						break;
					IExpr property = MatchTimeSpanProperty(expr);
					if (property != null)
					{
						expr = property;
						continue;
					}
					Token name = tokens.Peek();
					if (name.Type != TokenTypes.IDENTIFIER)
						break;
					name = tokens.Extract();
					if (tokens.Count == 0)
					{	// nothing follows the suffix; put it back and let the caller report it
						tokens.Push(name);
						break;
					}
					curToken = tokens.Extract();
					IExpr[] args = null;
					if (curToken.Type == TokenTypes.LPAREN)
					{
						if (takesFormat && tokens.Count > 0 && tokens.Peek().Type != TokenTypes.RPAREN)
						{
							curToken = tokens.Extract();
							IExpr format = await MatchExprAndOr().ConfigureAwait(false);
							if (curToken.Type != TokenTypes.RPAREN)
								throw new ParserException(Strings.Parser_ErrorP_BracketExpected + GetLocationInfoWithValue(curToken));
							curToken = tokens.Extract();
							expr = new FunctionFormat(expr, format);
							takesFormat = false;
							continue;
						}
						args = await ParsePostfixArgs().ConfigureAwait(false);
					}
					if (string.Equals(name.Value, "ToString", StringComparison.OrdinalIgnoreCase))
					{
						if (args != null && args.Length > 0)
							throw new ParserException(Strings.Parser_ErrorP_Invalid_function_arguments + GetLocationInfoWithValue(curToken));
						expr = ResolveMethodCall("CStr", new IExpr[] { expr });
						takesFormat = false;
					}
					else
					{
						ValidateMember(expr.GetTypeCode(), name.Value, args != null);
						expr = new FunctionMemberCall(expr, name.Value, args);
					}
					continue;
				}
				if (curToken.Type == TokenTypes.LPAREN)
				{
					IExpr[] args = await ParsePostfixArgs().ConfigureAwait(false);
					expr = new FunctionMemberCall(expr, null, args);
					takesFormat = false;
					continue;
				}
				break;
			}
			return expr;
		}

		private static void ValidateMember(TypeCode baseType, string member, bool hasCall)
		{
			string m = member.ToLowerInvariant();
			if (m == "tostring" || m == "equals" || m == "compareto")
				return;
			if (m == "length" || m == "count" || m == "year" || m == "month" || m == "day" || m == "hour"
				|| m == "minute" || m == "second" || m == "millisecond" || m == "dayofyear" || m == "dayofweek"
				|| m == "date" || m == "timeofday" || m == "ticks" || m == "kind")
			{
				if (hasCall)
					throw new ParserException("Member '" + member + "' is a property, not a call.");
				if (m == "length" || m == "count")
				{
					if (baseType != TypeCode.String && baseType != TypeCode.Object)
						throw new ParserException("Member '" + member + "' is not supported on " + baseType + ".");
				}
				else if (baseType != TypeCode.DateTime && baseType != TypeCode.Object)
					throw new ParserException("Member '" + member + "' is not supported on " + baseType + ".");
				return;
			}
			bool textMember = m == "contains" || m == "startswith" || m == "endswith" || m == "tolower"
				|| m == "tolowerinvariant" || m == "toupper" || m == "toupperinvariant" || m == "trim"
				|| m == "trimstart" || m == "trimend" || m == "substring" || m == "replace" || m == "remove"
				|| m == "insert" || m == "padleft" || m == "padright" || m == "split" || m == "tochararray"
				|| m == "indexof" || m == "lastindexof";
			bool dateMember = m == "adddays" || m == "addhours" || m == "addminutes" || m == "addseconds"
				|| m == "addmilliseconds" || m == "addmonths" || m == "addyears" || m == "toshortdatestring"
				|| m == "tolongdatestring" || m == "toshorttimestring" || m == "tolongtimestring";
			bool arrayMember = m == "getupperbound" || m == "getlowerbound" || m == "binarysearch";
			if (!textMember && !dateMember && !arrayMember)
				throw new ParserException("Member '" + member + "' is not supported.");
			if (!hasCall)
				throw new ParserException("Member '" + member + "' requires a call.");
			if (textMember && baseType != TypeCode.String && baseType != TypeCode.Object)
				throw new ParserException("Member '" + member + "' is not supported on " + baseType + ".");
			if (dateMember && baseType != TypeCode.DateTime && baseType != TypeCode.Object)
				throw new ParserException("Member '" + member + "' is not supported on " + baseType + ".");
			if (arrayMember && baseType != TypeCode.Object)
				throw new ParserException("Member '" + member + "' is not supported on " + baseType + ".");
		}

		private async Task<IExpr[]> ParsePostfixArgs()
		{
			curToken = tokens.Extract();
			var args = new List<IExpr>();
			if (curToken.Type == TokenTypes.RPAREN)
			{
				curToken = tokens.Count > 0 ? tokens.Extract() : curToken;
				return args.ToArray();
			}
			while (true)
			{
				args.Add(await MatchExprAndOr().ConfigureAwait(false));
				if (curToken.Type == TokenTypes.COMMA)
				{
					curToken = tokens.Extract();
					continue;
				}
				if (curToken.Type == TokenTypes.RPAREN)
				{
					curToken = tokens.Count > 0 ? tokens.Extract() : curToken;
					break;
				}
				throw new ParserException(Strings.Parser_ErrorP_BracketExpected + GetLocationInfoWithValue(curToken));
			}
			return args.ToArray();
		}

		// The lexer reads Fields!X.Value.ToLower() as the one name "Fields!X.Value.ToLower"
		// followed by "(". Split a member chain off a collection reference and put it back in
		// the stream for MatchPostfixCalls; leave anything else as it was.
		private void SplitMemberChain(Token source, string firstPart, ref string thirdPart)
		{
			if (thirdPart == null)
				return;
			int dot = thirdPart.IndexOf('.');
			if (dot <= 0 || dot == thirdPart.Length - 1)
				return;
			string baseProp = thirdPart.Substring(0, dot);
			string chain = thirdPart.Substring(dot + 1);
			bool known;
			switch (firstPart.ToLowerInvariant())
			{
				case "fields":
					known = string.Equals(baseProp, "Value", StringComparison.OrdinalIgnoreCase)
						|| string.Equals(baseProp, "IsMissing", StringComparison.OrdinalIgnoreCase);
					break;
				case "parameters":
					if (string.Equals(baseProp, "Value", StringComparison.OrdinalIgnoreCase)
						&& chain.StartsWith("Count", StringComparison.OrdinalIgnoreCase))
						return;
					known = string.Equals(baseProp, "Value", StringComparison.OrdinalIgnoreCase)
						|| string.Equals(baseProp, "Label", StringComparison.OrdinalIgnoreCase)
						|| string.Equals(baseProp, "Count", StringComparison.OrdinalIgnoreCase);
					break;
				case "reportitems":
					known = string.Equals(baseProp, "Value", StringComparison.OrdinalIgnoreCase);
					break;
				default:
					return;
			}
			if (!known)
				return;
			// .DateTime after the value is a no-op accessor, as NormalizeMemberRef treats it.
			if (string.Equals(chain, "DateTime", StringComparison.OrdinalIgnoreCase))
			{
				thirdPart = baseProp;
				return;
			}
			var inserted = new List<Token>();
			foreach (string segment in chain.Split('.'))
			{
				if (segment.Length == 0)
					return;
				inserted.Add(new Token(".", source.StartLine, source.StartCol, source.EndLine, source.EndCol, TokenTypes.DOT));
				inserted.Add(new Token(segment, source.StartLine, source.StartCol, source.EndLine, source.EndCol, TokenTypes.IDENTIFIER));
			}
			tokens.Push(curToken);
			for (int i = inserted.Count - 1; i >= 0; i--)
				tokens.Push(inserted[i]);
			curToken = tokens.Extract();
			thirdPart = baseProp;
		}

		// cType is one of: a built-in class (typeof), a type registered with RegisterType (annotated
		// there), or a type from a <CodeModules> assembly / the report's <Code> element. The last two
		// exist only because an assembly was loaded or compiled at runtime, which is flagged and
		// refused under Native AOT where it happens; parse-time lookup of their methods cannot be
		// annotated any further.
		[UnconditionalSuppressMessage("Trimming", "IL2072",
			Justification = "See comment above: unannotated types only come from runtime-loaded assemblies.")]
		[UnconditionalSuppressMessage("Trimming", "IL2075",
			Justification = "Only the built-in system types in ResolveMethodCall's switch reach this lookup.")]
		private IExpr ResolveMethodCall(string fullname, IExpr[] args)
		{
			string cls, method;
			int idx = fullname.LastIndexOf('.');
			if (idx > 0)
			{
				cls = fullname.Substring(0, idx);
				method = fullname.Substring(idx+1);
			}
			else
			{
				cls = "";
				method = fullname;
			}

			// A method of Now or Today: Today.AddDays(-7), DateTime.Now.ToString("yyyy")
			var (dateSource, dateRest) = SplitDateSource(cls);
			if (dateSource != null && dateRest == null)
			{
				IExpr call = DateMemberCall(dateSource, method, args, false);
				if (call != null)
					return call;
			}

			// TimeSpan.FromDays ... FromMilliseconds
			if (args.Length == 1 && method.StartsWith("From", StringComparison.OrdinalIgnoreCase)
				&& (string.Equals(cls, "TimeSpan", StringComparison.OrdinalIgnoreCase) || string.Equals(cls, "System.TimeSpan", StringComparison.OrdinalIgnoreCase)))
			{
				IExpr span = VbFunctionCall("TimeSpan" + method, args);
				if (span != null)
					return span;
			}

			// Fill out the argument types
			Type[] argTypes = new Type[args.Length];
			for (int i=0; i < args.Length; i++)
			{
				argTypes[i] = XmlUtil.GetTypeFromTypeCode(args[i].GetTypeCode());
			}
			// See if this is a function within the Code element
			Type cType=null;
			bool bCodeFunction = false;
			if (cls == "" || cls.ToLower() == "code")
			{
				cType = idLookup.CodeClassType;					// get the code class type
				if (cType != null)
				{
					if (XmlUtil.GetCodeMethod(cType, method, argTypes) == null)
						cType = null;		// try for the method in the instance
					else 
						bCodeFunction = true;
				}
				if (cls != "" && !bCodeFunction)
				{
					// AOT registered-provider path: no compiled class to inspect at parse time
					if (cls.ToLower() == "code" && (RdlEngineConfig.CodeProviderFactory != null || RdlEngineConfig.HasPrecompiledCode))
						return new FunctionCode(method, args, TypeCode.Object);
					throw new ParserException(string.Format(Strings.Parser_ErrorP_NotCodeMethod, method));
				}
			}

			// See if this is a function within the instance classes
			ReportClass rc=null;
			if (cType == null)
			{
				rc = idLookup.LookupInstance(cls);	// is this an instance variable name?
				if (rc == null)
				{
					cType=idLookup.LookupType(cls);				// no, must be a static class reference
				}
				else
				{
					cType= idLookup.LookupType(rc.ClassName);	// yes, use the classname of the ReportClass
				}
			}
			string syscls = null;

			if (cType == null)
			{	// ok try for some of the system functions; reports qualify these both ways
				// ("Convert.ToInt32" and "System.Convert.ToInt32").
				string clsKey = cls.StartsWith("System.", StringComparison.Ordinal) ? cls.Substring(7) : cls;
				(cType, syscls) = clsKey switch
				{
					"Math"      => (typeof(System.Math),    "System.Math"),
					"String"    => (typeof(string),          "System.String"),
					"Convert"   => (typeof(System.Convert),  "System.Convert"),
					"Financial" => (typeof(Financial),       "Majorsilence.Reporting.Rdl.Financial"),
					_           => (typeof(VBFunctions),     "Majorsilence.Reporting.Rdl.VBFunctions"),
				};
			}

			if (cType == null)
			{
				string err;
				if (cls == null || cls.Length == 0)
					err = String.Format(Strings.Parser_ErrorP_FunctionUnknown, method);
				else
					err = String.Format(Strings.Parser_ErrorP_ClassUnknown, cls);

				throw new ParserException(err);
			}

			IExpr result=null;

			MethodInfo mInfo = bCodeFunction ? XmlUtil.GetCodeMethod(cType, method, argTypes) : XmlUtil.GetMethod(cType, method, argTypes);
			if (mInfo == null)
			{
				// A system class's overloads resolve by exact parse-time argument type, so an
				// argument whose type could not be inferred (Object) never binds -- e.g.
				// Convert.ToBase64String(First(Fields!X.Value, "DS")), or String.Join over a
				// multi-value parameter, which is an ArrayList. Each of these two classes has
				// a mirror carrying object-tolerant versions under the same names, the same
				// argument order and the same meaning.
				//
				// Only these two, and only to their own mirror. VBFunctions is VB's runtime
				// library and shares names with System methods that take their arguments
				// differently -- VB's Join(values, delimiter) against String.Join(separator,
				// values) -- so letting String or Math reach it would turn a parse error into
				// quietly wrong text rather than a fix.
				Type mirror = cType == typeof(System.Convert) ? typeof(VBFunctions)
					: cType == typeof(string) ? typeof(StringFunctions)
					: null;

				MethodInfo fallback = mirror == null ? null : XmlUtil.GetMethod(mirror, method, argTypes);
				if (fallback != null)
				{
					cType = mirror;
					syscls = mirror.FullName;
					mInfo = fallback;
				}
			}
            if (mInfo == null && cType != null && syscls != null
                && Array.IndexOf(argTypes, typeof(object)) >= 0)
            {
                // A runtime-typed argument (for example IIf of two numeric types) has no
                // parse-time overload. Let FunctionSystem resolve the overload from the
                // value's type when it evaluates.
                foreach (MethodInfo candidate in cType.GetMethods(BindingFlags.IgnoreCase | BindingFlags.Public | BindingFlags.Static))
                {
                    if (string.Equals(candidate.Name, method, StringComparison.OrdinalIgnoreCase)
                        && candidate.GetParameters().Length == argTypes.Length)
                        return new FunctionSystem(syscls, method, args, TypeCode.Object);
                }
            }
            if (mInfo == null && cType != null && syscls == null
                && Array.IndexOf(argTypes, typeof(object)) >= 0
                && XmlUtil.HasCompatibleMethod(cType, method, argTypes.Length))
            {
                // The report's own instance or static class method with a runtime-typed argument:
                // resolve the overload from the value's type when it evaluates.
                if (rc == null)
                    return new FunctionCustomStatic(idLookup.CMS, cls, method, args, TypeCode.Object);
                return new FunctionCustomInstance(rc, method, args, TypeCode.Object);
            }
            if (mInfo == null)
            {
                string err;
                if (cls == null || cls.Length == 0)
					err = String.Format(Strings.Parser_ErrorP_FunctionUnknown, method);
                else
                    err = String.Format(Strings.Parser_ErrorP_FunctionOfClassUnknown, method, cls);

                throw new ParserException(err);
            }

            // when nullable object (e.g. DateTime?, int?,...)
            //    we need to get the underlying type
            Type t = mInfo.ReturnType;
            if (Type.GetTypeCode(t) == TypeCode.Object)
            {
                try
                {
                    t = Nullable.GetUnderlyingType(t);
                }
                catch { }  // ok if it fails; must not be nullable object
            }
            // obtain the TypeCode
			TypeCode tc = Type.GetTypeCode(t);
			if (bCodeFunction)
				result = new FunctionCode(method, args, tc);
			else if (syscls != null)
				result = new FunctionSystem(syscls, method, args, tc);
			else if (rc == null)
				result = new FunctionCustomStatic(idLookup.CMS, cls, method, args, tc);
			else
				result = new FunctionCustomInstance(rc, method, args, tc);

			return result;
		}

		// A missing field renders as Nothing, but the design-time expression checker still needs
		// the report item's name so it can tell this warning belongs to the probe expression.
		private static string MissingFieldMessage(NameLookup lu, string field)
		{
			ReportLink rl = lu?.Context;
			while (rl != null && !(rl is ReportItem))
				rl = rl.Parent;
			string prefix = "Expression";
			if (rl is ReportItem ri && ri.Name != null && !string.IsNullOrEmpty(ri.Name.Nm))
				prefix = ri.Name.Nm + " expression";
			return prefix + ": Field '" + field + "' is not in the dataset; it is treated as Nothing.";
		}
	}

}

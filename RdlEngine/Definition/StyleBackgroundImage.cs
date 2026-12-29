
using System;
using System.Xml;
using System.Text;
using System.IO;
using Draw2 = Majorsilence.Forms.Drawing;
using Majorsilence.Forms.Drawing.Imaging;
using System.Globalization;
using System.Threading;
using System.Net;
using System.Threading.Tasks;
using System.Net.Http;
using Majorsilence.Reporting.Rdl.Utility;


namespace Majorsilence.Reporting.Rdl
{
    ///<summary>
    /// Represents the background image information in a Style.
    ///</summary>
    [Serializable]
	internal class StyleBackgroundImage : ReportLink
	{
		StyleBackgroundImageSourceEnum _Source;	// Identifies the source of the image:
		Expression _Value;	// (string) See Source. Expected datatype is string or
							// binary, depending on Source. If the Value is
							// null, no background image is displayed.
		Expression _MIMEType;	// (string) The MIMEType for the image.
							// Valid values are: image/bmp, image/jpeg,
							// image/gif, image/png, image/x-png
							// Required if Source = Database. Ignored otherwise.
		Expression _BackgroundRepeat;	// (Enum BackgroundRepeat) Indicates how the background image should
							// repeat to fill the available space: Default: Repeat
		bool _ConstantImage;	// true if constant image
	
		internal StyleBackgroundImage(ReportDefn r, ReportLink p, XmlNode xNode) : base(r, p)
		{
			_Source=StyleBackgroundImageSourceEnum.Unknown;
			_Value=null;
			_MIMEType=null;
			_BackgroundRepeat=null;
			_ConstantImage=false;

			// Loop thru all the child nodes
			foreach(XmlNode xNodeLoop in xNode.ChildNodes)
			{
				if (xNodeLoop.NodeType != XmlNodeType.Element)
					continue;
				switch (xNodeLoop.Name)
				{
					case "Source":
						_Source = StyleBackgroundImageSource.GetStyle(xNodeLoop.InnerText);
						break;
					case "Value":
						_Value = new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "MIMEType":
						_MIMEType = new Expression(r, this, xNodeLoop, ExpressionType.String);
						break;
					case "BackgroundRepeat":
						_BackgroundRepeat = new Expression(r, this, xNodeLoop, ExpressionType.Enum);
						break;
					default:	
						// don't know this element - log it
						OwnerReport.rl.LogError(4, "Unknown BackgroundImage element '" + xNodeLoop.Name + "' ignored.");
						break;
				}
			}
			if (_Source == StyleBackgroundImageSourceEnum.Unknown)
				OwnerReport.rl.LogError(8, "BackgroundImage requires the Source element.");
			if (_Value == null)
				OwnerReport.rl.LogError(8, "BackgroundImage requires the Value element.");
			
		}

		// Handle parsing of function in final pass
		async override internal Task FinalPass()
		{
			if (_Value != null)
                await _Value.FinalPass().ConfigureAwait(false);
			if (_MIMEType != null)
                await _MIMEType.FinalPass().ConfigureAwait(false);
			if (_BackgroundRepeat != null)
                await _BackgroundRepeat.FinalPass().ConfigureAwait(false);

			_ConstantImage = await IsConstant().ConfigureAwait(false);
			return;
		}

		// Generate a CSS string from the specified styles
		internal async Task<string> GetCSS(Report rpt, Row row, bool bDefaults)
		{
			StringBuilder sb = new StringBuilder();

			// TODO: need to handle other types of sources
			if (_Value != null && _Source==StyleBackgroundImageSourceEnum.External)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "background-image:url(\"{0}\");", await _Value.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				return "background-image:none;";	
            			
			if (_BackgroundRepeat != null)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "background-repeat:{0};", await _BackgroundRepeat.EvaluateString(rpt, row).ConfigureAwait(false));
			else if (bDefaults)
				sb.AppendFormat(NumberFormatInfo.InvariantInfo, "background-repeat:repeat;");

			return sb.ToString();
		}

		internal async Task<bool> IsConstant()
		{
			if (_Source == StyleBackgroundImageSourceEnum.Database)
				return false;

			bool rc = true;

			if (_Value != null)
				rc = await _Value.IsConstant().ConfigureAwait(false);
			if (!rc)
				return false;

			if (_BackgroundRepeat != null)
				rc = await _BackgroundRepeat.IsConstant().ConfigureAwait(false);

			return rc;
		}
	
		internal async Task<PageImage> GetPageImage(Report rpt, Row row)
		{
			string mtype=null; 
			Stream strm=null;
			Draw2.Image im=null;
			PageImage pi=null;

			WorkClass wc = GetWC(rpt);
			if (wc.PgImage != null)
			{	// have we already generated this one
				// reuse most of the work; only position will likely change
				pi = new PageImage(wc.PgImage.ImgFormat, wc.PgImage.GetImageData(), wc.PgImage.SamplesW, wc.PgImage.SamplesH);
				pi.Name = wc.PgImage.Name;				// this is name it will be shared under
				pi.SI = new StyleInfo();	// this will just default everything
				pi.Repeat = wc.PgImage.Repeat;
				return pi;
			}

			try 
			{
				(strm, mtype) = await GetImageStream(rpt, row).ConfigureAwait(false);
                if (strm == null)
                {
                    rpt.rl.LogError(4, string.Format("Unable to load image {0}.", 
                        this._Value==null?"": await _Value.EvaluateString(rpt, row).ConfigureAwait(false)));
                    return null;
                }
                im = Draw2.Image.FromStream(strm);
				int height = im.Height;
				int width = im.Width;
				MemoryStream ostrm = new MemoryStream();
				ImageFormat imf;
				//				if (mtype.ToLower() == "image/jpeg")    //TODO: how do we get png to work
				//					imf = ImageFormat.Jpeg;
				//				else

                imf = ImageFormat.Jpeg;
               ImageCodecInfo[] info;
                info = ImageCodecInfo.GetImageEncoders();
                Draw2.Imaging.EncoderParameters encoderParameters;
                encoderParameters = new Draw2.Imaging.EncoderParameters(1);
                encoderParameters.Param[0] = new Draw2.Imaging.EncoderParameter(Draw2.Imaging.Encoder.Quality, ImageQualityManager.EmbeddedImageQuality);
               ImageCodecInfo codec = null;
                for (int i = 0; i < info.Length; i++)
                {
                    if (info[i].FormatDescription == "JPEG")
                    {
                        codec = info[i];
                        break;
                    }
                }
                im.Save(ostrm, codec, encoderParameters);

				byte[] ba = ostrm.ToArray();
				ostrm.Close();
				pi = new PageImage(imf, ba, width, height);
				pi.SI = new StyleInfo();	// this will just default everything
				if (_BackgroundRepeat != null)
				{
					string r = (await _BackgroundRepeat.EvaluateString(rpt, row).ConfigureAwait(false)).ToLower();
					switch (r)
					{
						case "repeat":
							pi.Repeat = ImageRepeat.Repeat;
							break;
						case "repeatx":
							pi.Repeat = ImageRepeat.RepeatX;
							break;
						case "repeaty":
							pi.Repeat = ImageRepeat.RepeatY;
							break;
						case "norepeat":
						default:
							pi.Repeat = ImageRepeat.NoRepeat;
							break;
					}
				}
				else
					pi.Repeat = ImageRepeat.Repeat;

				if (_ConstantImage)
				{
					wc.PgImage = pi;
					// create unique name; PDF generation uses this to optimize the saving of the image only once
					pi.Name = "pi" + Interlocked.Increment(ref Parser.Counter).ToString();	// create unique name
				}
			}
			finally
			{
				if (strm != null)
					strm.Close();
				if (im != null)
					im.Dispose();
			}
			return pi;
		}

        async Task<(Stream stream, string mtype)> GetImageStream(Report rpt, Row row)
        {
            string mtype = null;
            Stream strm = null;
            try
            {
                switch (this._Source)
                {
                    case StyleBackgroundImageSourceEnum.Database:
                        if (_MIMEType == null)
                            return (null, mtype);
                        mtype = await _MIMEType.EvaluateString(rpt, row).ConfigureAwait(false);
                        object o = await _Value.Evaluate(rpt, row).ConfigureAwait(false);
                        strm = new MemoryStream((byte[])o);
                        break;
                    case StyleBackgroundImageSourceEnum.Embedded:
                        string name = await _Value.EvaluateString(rpt, row).ConfigureAwait(false);
                        EmbeddedImage ei = (EmbeddedImage)OwnerReport.LUEmbeddedImages[name];
                        mtype = ei.MIMEType;
                        byte[] ba = Convert.FromBase64String(ei.ImageData);
                        strm = new MemoryStream(ba);
                        break;
                    case StyleBackgroundImageSourceEnum.External:
                        string fname = await _Value.EvaluateString(rpt, row).ConfigureAwait(false);
                        mtype = Image.GetMimeType(fname);
                        IExternalImageResolver resolver = rpt.ExternalImageResolver;
                        if (resolver != null)
                        {
                            // The host owns every external fetch, background images included: this
                            // path's own HttpClient follows redirects and its FileStream opens any
                            // server path, neither of which a host-supplied value may reach.
                            var resolverCached = rpt.GetExternalImage(fname);
                            if (resolverCached != null)
                            {
                                strm = new MemoryStream(resolverCached.Content);
                                mtype = resolverCached.MimeType ?? mtype;
                                break;
                            }

                            ExternalImageResult resolved = await resolver.Resolve(fname, null, null,
                                System.Threading.CancellationToken.None).ConfigureAwait(false);
                            if (resolved == null || resolved.Content == null)
                                break;      // strm stays null: the engine's missing-image behaviour

                            rpt.AddExternalImage(fname, resolved.Content, resolved.MimeType);
                            mtype = resolved.MimeType ?? mtype;
                            strm = new MemoryStream(resolved.Content);
                            break;
                        }
                        if (fname.StartsWith("http:") ||
                            fname.StartsWith("file:") ||
                            fname.StartsWith("https:"))
                        {
                            using (HttpClient client = new HttpClient())
                            {
                                client.AddMajorsilenceReportingUserAgent();
                                HttpResponseMessage response = await client.GetAsync(fname).ConfigureAwait(false);
                                if (response.IsSuccessStatusCode)
                                {
                                    strm = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                                }
                            }
                        }
                        else
                            strm = new FileStream(fname, System.IO.FileMode.Open, FileAccess.Read);
                        break;
                    default:
                        return (null, mtype);
                }
            }
            catch
            {
                if (strm != null)
                {
                    strm.Close();
                    strm = null;
                }
            }

            return (strm, mtype);
        }

		static internal string GetCSSDefaults()
		{
			return "background-image:none;";
		}

		internal StyleBackgroundImageSourceEnum Source
		{
			get { return  _Source; }
			set {  _Source = value; }
		}

		internal Expression Value
		{
			get { return  _Value; }
			set {  _Value = value; }
		}

		internal Expression MIMEType
		{
			get { return  _MIMEType; }
			set {  _MIMEType = value; }
		}

		internal Expression BackgroundRepeat
		{
			get { return  _BackgroundRepeat; }
			set {  _BackgroundRepeat = value; }
		}

		private WorkClass GetWC(Report rpt)
		{
			WorkClass wc = rpt.Cache.Get(this, "wc") as WorkClass;
			if (wc == null)
			{
				wc = new WorkClass();
				rpt.Cache.Add(this, "wc", wc);
			}
			return wc;
		}

		private void RemoveWC(Report rpt)
		{
			rpt.Cache.Remove(this, "wc");
		}

		class WorkClass
		{
			internal PageImage PgImage;	// When ConstantImage is true this will save the PageImage for reuse
			internal WorkClass()
			{
				PgImage=null;
			}
		}
	}

	internal enum BackgroundRepeat
	{
		Repeat,			// repeat image in both x and y directions
		NoRepeat,		// don't repeat
		RepeatX,		// repeat image in x direction
		RepeatY			// repeat image in y direction
	}
}

//
//   SubSonic - http://subsonicproject.com
//
//   The contents of this file are subject to the New BSD
//   License (the "License"); you may not use this file
//   except in compliance with the License.
//

using System;
using System.IO;

namespace Stump.ORM.SubSonic.DataProviders.Log
{
    public sealed class TextWriterLogAdapter : ILogAdapter
    {
        public TextWriterLogAdapter(TextWriter writer)
        {
            Writer = writer;
        }

        public TextWriter Writer { get; private set; }

        public void Log(string message)
        {
            if (Writer != null)
                Writer.WriteLine(message);
        }
    }
}

//
//   SubSonic - http://subsonicproject.com
//
//   The contents of this file are subject to the New BSD
//   License (the "License"); you may not use this file
//   except in compliance with the License.
//

using System;

namespace Stump.ORM.SubSonic.DataProviders.Log
{
    public sealed class DelegatingLogAdapter : ILogAdapter
    {
        private readonly Action<string> m_logger;

        public DelegatingLogAdapter(Action<string> logger)
        {
            if (logger == null)
                throw new ArgumentNullException("logger");

            m_logger = logger;
        }

        public void Log(string message)
        {
            m_logger(message);
        }
    }
}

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
    /// <summary>
    /// Receives the SQL text emitted by a SubSonic data provider.
    /// </summary>
    public interface ILogAdapter
    {
        void Log(string message);
    }
}

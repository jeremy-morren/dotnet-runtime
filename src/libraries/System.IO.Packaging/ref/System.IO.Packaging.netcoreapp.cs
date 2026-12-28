// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// ------------------------------------------------------------------------------
// Changes to this file must follow the https://aka.ms/api-review process.
// ------------------------------------------------------------------------------

namespace System.IO.Packaging
{
    public sealed partial class ZipPackage : System.IO.Packaging.Package
    {
        public System.DateTimeOffset? EntryLastWriteTime { get { throw null; } set { } }
    }
}

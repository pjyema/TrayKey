// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tests;

/// <summary>A failure that carries a Windows HRESULT, as the exception from a COM call does: the one the capture code looks at, made without
/// constructing the runtime's own reserved COMException.</summary>
internal sealed class HResultException : Exception
{
    public HResultException(string message, int hresult)
        : base(message)
    {
        HResult = hresult;
    }
}

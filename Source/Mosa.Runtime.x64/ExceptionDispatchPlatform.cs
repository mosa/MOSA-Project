// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.x64;

internal sealed class ExceptionDispatchPlatform : Runtime.ExceptionDispatchPlatform
{
	public static readonly ExceptionDispatchPlatform Instance = new();

	private ExceptionDispatchPlatform()
	{
	}

	public override uint CallSiteOffset => 1;

	public override void FrameJump(Pointer address, Pointer stack, Pointer frame, Pointer exceptionObject)
		=> Native.FrameJump(address, stack, frame, exceptionObject);

	public override void LocalHandlerJump(Pointer address, Pointer frame, Pointer exceptionObject)
		=> Native.LocalHandlerJump(address, frame, exceptionObject);

	public override uint CallExceptionFunclet(Pointer address, Pointer frame, ref ExceptionDispatchContext context,
		int contextSlotOffset, int objectSlotOffset, Pointer exceptionObject)
		=> Native.CallExceptionFunclet(address, frame, ref context, contextSlotOffset, objectSlotOffset, exceptionObject);

	public override void ResumeExceptionFunclet(Pointer context, uint status)
		=> Native.ResumeExceptionFunclet(context, status);

	public override void UnhandledException(Pointer exceptionObject, uint depth, Pointer initialStackFrame)
	{
		Runtime.Internal.ReportUnhandledException(exceptionObject, depth, initialStackFrame,
			Native.GetCR0(), Native.GetCR2(), Native.GetCR3(), Native.GetCR4());
		Runtime.Internal.Fault(0XBAD00002, depth);
	}
}

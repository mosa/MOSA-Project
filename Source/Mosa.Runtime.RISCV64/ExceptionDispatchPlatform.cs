// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

internal sealed class ExceptionDispatchPlatform : Runtime.ExceptionDispatchPlatform
{
	public static readonly ExceptionDispatchPlatform Instance = new();

	private ExceptionDispatchPlatform()
	{
	}

	// Every managed call now ends in a four-byte JALR instruction.
	public override uint CallSiteOffset => 4;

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
		// Kernel fail-fast services are not available yet. Trap explicitly rather
		// than returning or silently ignoring an unhandled managed exception.
		Native.FatalBreak();
		while (true)
			Native.Nop();
	}
}

// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Architecture-specific operations used by the shared exception dispatcher.
/// </summary>
public abstract class ExceptionDispatchPlatform
{
	public abstract uint CallSiteOffset { get; }

	public abstract void FrameJump(Pointer address, Pointer stack, Pointer frame, Pointer exceptionObject);

	public abstract void LocalHandlerJump(Pointer address, Pointer frame, Pointer exceptionObject);

	public abstract uint CallExceptionFunclet(Pointer address, Pointer frame, ref ExceptionDispatchContext context,
		int contextSlotOffset, int objectSlotOffset, Pointer exceptionObject);

	public abstract void ResumeExceptionFunclet(Pointer context, uint status);

	public abstract void UnhandledException(Pointer exceptionObject, uint depth, Pointer initialStackFrame);
}

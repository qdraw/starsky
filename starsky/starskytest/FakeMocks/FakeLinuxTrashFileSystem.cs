using System;
using starsky.foundation.native.Trash.Helpers;

namespace starskytest.FakeMocks;

/// <summary>
///     Simulates a trash on another device: each hook runs before the real operation and
///     can throw (or change the disk) to make that step fail
/// </summary>
internal sealed class FakeLinuxTrashFileSystem : LinuxTrashFileSystem
{
	public Action<string>? OnCreateDirectory { get; set; }
	public Action<string, string>? OnMoveFile { get; set; }
	public Action<string, string>? OnMoveDirectory { get; set; }
	public Action<string, string>? OnCopyFile { get; set; }
	public Action<string>? OnDeleteFile { get; set; }
	public Action<string>? OnDeleteDirectory { get; set; }

	public override void CreateDirectory(string path)
	{
		OnCreateDirectory?.Invoke(path);
		base.CreateDirectory(path);
	}

	public override void MoveFile(string source, string target)
	{
		OnMoveFile?.Invoke(source, target);
		base.MoveFile(source, target);
	}

	public override void MoveDirectory(string source, string target)
	{
		OnMoveDirectory?.Invoke(source, target);
		base.MoveDirectory(source, target);
	}

	public override void CopyFile(string source, string target)
	{
		OnCopyFile?.Invoke(source, target);
		base.CopyFile(source, target);
	}

	public override void DeleteFile(string path)
	{
		OnDeleteFile?.Invoke(path);
		base.DeleteFile(path);
	}

	public override void DeleteDirectory(string path)
	{
		OnDeleteDirectory?.Invoke(path);
		base.DeleteDirectory(path);
	}
}

using System.Windows.Forms;

namespace ImageUploader.Uploaders;

public interface IUploader
{
	string Status { get; set; }

	string ServiceName { get; }

	TabPage SettingsTabPage { get; set; }

	string UploadImage(string file);

	void Load(TabPage settingsTabPage);
}

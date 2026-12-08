using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Xml.Linq;
using System.IO;
using IOPath = System.IO.Path;

namespace LanChat
{
    public partial class MainWindow : Window
    {

        private string userName = "";
        private string peerIpAddress = "";

        public MainWindow()
        {
            InitializeComponent();

            _ = ReceiveMessageAsync();
            _ = FileServerAsync();
        }

        private async void SendButton_Click(object sender, RoutedEventArgs e)
        {
            string message = SendBox.Text;

            if (string.IsNullOrWhiteSpace(message))
                return;

            SendButton.IsEnabled = false;

            try
            {
                await SendMessageAsync(
                    peerIpAddress,
                    userName,
                    message
                );

                ChatHistoryBox.AppendText(
                    $"You: {message}{Environment.NewLine}"
                );

                SendBox.Clear();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Could not send message:\n\n{ex.Message}",
                    "LanChat Error"
                );
            }
            finally
            {
                SendButton.IsEnabled = true;
            }
        }

        private async Task SendMessageAsync(string ipAddress, string name, string message)
        {
            int port = 42100;

            using TcpClient client = new TcpClient();

            Console.WriteLine($"Connecting to {ipAddress}:{port}...");

            await client.ConnectAsync(ipAddress, port);

            Console.WriteLine("Connected!");

            using NetworkStream stream = client.GetStream();

            using StreamWriter writer = new StreamWriter(stream, Encoding.UTF8);

            string fullMessage = $"{name}: {message}";

            await writer.WriteLineAsync(fullMessage);

            await writer.FlushAsync();
        }

        private async Task ReceiveMessageAsync()
        {
            int port = 42100;
            TcpListener listener = new TcpListener(IPAddress.Any, port);

            listener.Start();

            Console.WriteLine($"Listening for incoming messages on port {port}...");

            while (true)
            {
                TcpClient client =
                    await listener.AcceptTcpClientAsync();

                _ = HandleIncomingMessageAsync(client);
            }
        }

        private async Task HandleIncomingMessageAsync(TcpClient client)
        {
            using (client)
            {
                using NetworkStream stream = client.GetStream();

                using StreamReader reader =
                    new StreamReader(stream, Encoding.UTF8);

                string? message =
                    await reader.ReadLineAsync();

                if (string.IsNullOrWhiteSpace(message))
                    return;

                if (message.StartsWith("FILE_OFFER|"))
                {
                    HandleFileOffer(message);
                    return;
                }

                Dispatcher.Invoke(() =>
                {
                    ChatHistoryBox.AppendText(
                        message + Environment.NewLine
                    );
                });
            }
        }

        private void SetupContinueButton_Click(object sender, RoutedEventArgs e)
        {
            userName = NameInputBox.Text.Trim();
            peerIpAddress = IpInputBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(userName))
            {
                MessageBox.Show("Please enter a name.");
                return;
            }

            if (!IPAddress.TryParse(peerIpAddress, out _))
            {
                MessageBox.Show("Please enter a valid IP address.");
                return;
            }

            SetupGrid.Visibility = Visibility.Collapsed;
            ChatGrid.Visibility = Visibility.Visible;
        }

        private async void SendFileButton_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dialog =
                new Microsoft.Win32.OpenFileDialog();

            if (dialog.ShowDialog() == true)
            {
                await ShareFileAsync(dialog.FileName);
            }
        }

        private void FileDropZone_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }

            e.Handled = true;
        }

        private async void FileDropZone_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            string[] files =
                (string[])e.Data.GetData(DataFormats.FileDrop);

            if (files.Length == 0)
                return;

            string filePath = files[0];

            if (!File.Exists(filePath))
            {
                MessageBox.Show("Please drop a file, not a folder.");
                return;
            }

            string fileName = IOPath.GetFileName(filePath);

            FileDropText.Text = $"Sending: {fileName}";

            try
            {
                await ShareFileAsync(filePath);

                FileDropText.Text =
                    $"Shared: {fileName}";
            }
            catch (Exception ex)
            {
                FileDropText.Text = "Drop a file here";

                MessageBox.Show(
                    $"File transfer failed:\n\n{ex.Message}",
                    "LanChat"
                );
            }
        }

        private async Task ShareFileAsync(string filePath)
        {
            string fileId = Guid.NewGuid().ToString();

            string fileName =
                IOPath.GetFileName(filePath);

            FileInfo info =
                new FileInfo(filePath);

            SharedFile sharedFile =
                new SharedFile
                {
                    Id = fileId,
                    FileName = fileName,
                    FilePath = filePath,
                    FileSize = info.Length
                };

            sharedFiles[fileId] = sharedFile;

            string offer =
                $"FILE_OFFER|{fileId}|{fileName}|{info.Length}";

            await SendRawMessageAsync(
                peerIpAddress,
                offer
            );
        }

        private class SharedFile
        {
            public string Id { get; set; } = "";
            public string FileName { get; set; } = "";
            public string FilePath { get; set; } = "";
            public long FileSize { get; set; }
        }

        private readonly Dictionary<string, SharedFile> sharedFiles = new();

        private async Task SendRawMessageAsync(string ipAddress, string data)
        {
            int port = 42100;

            using TcpClient client =
                new TcpClient();

            await client.ConnectAsync(
                ipAddress,
                port
            );

            using NetworkStream stream =
                client.GetStream();

            using StreamWriter writer =
                new StreamWriter(
                    stream,
                    Encoding.UTF8
                );

            await writer.WriteLineAsync(data);
            await writer.FlushAsync();
        }

        private void HandleFileOffer(string message)
        {
            string[] parts =
                message.Split('|', 4);

            if (parts.Length != 4)
                return;

            string fileId = parts[1];
            string fileName = parts[2];

            if (!long.TryParse(
                parts[3],
                out long fileSize))
            {
                return;
            }

            Dispatcher.Invoke(() =>
            {
                ReceivedFilesList.Items.Add(
                    new ReceivedFileOffer
                    {
                        Id = fileId,
                        FileName = fileName,
                        FileSize = fileSize
                    }
                );
            });
        }

        private class ReceivedFileOffer
        {
            public string Id { get; set; } = "";
            public string FileName { get; set; } = "";
            public long FileSize { get; set; }

            public override string ToString()
            {
                double mb =
                    FileSize / 1024.0 / 1024.0;

                return $"{FileName} ({mb:F2} MB)";
            }
        }

        private async Task FileServerAsync()
        {
            int filePort = 42101;

            TcpListener listener =
                new TcpListener(
                    IPAddress.Any,
                    filePort
                );

            listener.Start();

            Console.WriteLine(
                $"File server listening on {filePort}..."
            );

            while (true)
            {
                TcpClient client =
                    await listener.AcceptTcpClientAsync();

                _ = HandleFileRequestAsync(client);
            }
        }

        private async Task HandleFileRequestAsync(TcpClient client)
        {
            using (client)
            {
                using NetworkStream stream =
                    client.GetStream();

                using BinaryReader reader =
                    new BinaryReader(
                        stream,
                        Encoding.UTF8,
                        leaveOpen: true
                    );

                using BinaryWriter writer =
                    new BinaryWriter(
                        stream,
                        Encoding.UTF8,
                        leaveOpen: true
                    );

                string fileId =
                    reader.ReadString();

                if (!sharedFiles.TryGetValue(
                    fileId,
                    out SharedFile? file))
                {
                    writer.Write(false);
                    writer.Flush();
                    return;
                }

                if (!File.Exists(file.FilePath))
                {
                    writer.Write(false);
                    writer.Flush();
                    return;
                }

                writer.Write(true);
                writer.Write(file.FileName);
                writer.Write(file.FileSize);
                writer.Flush();

                using FileStream fileStream =
                    File.OpenRead(file.FilePath);

                await fileStream.CopyToAsync(stream);
                await stream.FlushAsync();
            }
        }

        private async void DownloadFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (ReceivedFilesList.SelectedItem
                is not ReceivedFileOffer offer)
            {
                MessageBox.Show(
                    "Select a file first."
                );

                return;
            }

            Microsoft.Win32.SaveFileDialog dialog =
                new Microsoft.Win32.SaveFileDialog
                {
                    FileName = offer.FileName
                };

            if (dialog.ShowDialog() != true)
                return;

            try
            {
                await DownloadFileAsync(
                    peerIpAddress,
                    offer.Id,
                    dialog.FileName
                );

                MessageBox.Show(
                    $"Downloaded {offer.FileName}"
                );
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Download failed:\n\n{ex.Message}",
                    "LanChat Error"
                );
            }
        }

        private async Task DownloadFileAsync(string peerIpAddress, string fileId, string savePath)
        {
            int filePort = 42101;

            using TcpClient client =
                new TcpClient();

            await client.ConnectAsync(
                peerIpAddress,
                filePort
            );

            using NetworkStream stream =
                client.GetStream();

            using BinaryWriter writer =
                new BinaryWriter(
                    stream,
                    Encoding.UTF8,
                    leaveOpen: true
                );

            using BinaryReader reader =
                new BinaryReader(
                    stream,
                    Encoding.UTF8,
                    leaveOpen: true
                );

            writer.Write(fileId);
            writer.Flush();

            bool available =
                reader.ReadBoolean();

            if (!available)
            {
                throw new Exception(
                    "The file is no longer available."
                );
            }

            string fileName =
                reader.ReadString();

            long fileSize =
                reader.ReadInt64();

            using FileStream output =
                File.Create(savePath);

            byte[] buffer =
                new byte[64 * 1024];

            long remaining =
                fileSize;

            while (remaining > 0)
            {
                int amountToRead =
                    (int)Math.Min(
                        buffer.Length,
                        remaining
                    );

                int bytesRead =
                    await stream.ReadAsync(
                        buffer.AsMemory(
                            0,
                            amountToRead
                        )
                    );

                if (bytesRead == 0)
                {
                    throw new EndOfStreamException(
                        "Connection ended before the file finished."
                    );
                }

                await output.WriteAsync(
                    buffer.AsMemory(
                        0,
                        bytesRead
                    )
                );

                remaining -= bytesRead;
            }
        }

    }
}


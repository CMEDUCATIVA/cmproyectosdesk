// El proyecto activa WinForms únicamente para el icono de bandeja, y eso mete
// System.Windows.Forms en los using implícitos. Estos alias fijan de una vez que, salvo
// mención expresa, los tipos con nombre repetido son siempre los de WPF.

global using Application = System.Windows.Application;
global using Brush = System.Windows.Media.Brush;
global using Button = System.Windows.Controls.Button;
global using Clipboard = System.Windows.Clipboard;
global using Color = System.Windows.Media.Color;
global using ColorConverter = System.Windows.Media.ColorConverter;
global using Colors = System.Windows.Media.Colors;
global using FontFamily = System.Windows.Media.FontFamily;
global using ContextMenu = System.Windows.Controls.ContextMenu;
global using Cursor = System.Windows.Input.Cursor;
global using Cursors = System.Windows.Input.Cursors;
global using DataFormats = System.Windows.DataFormats;
global using DataObject = System.Windows.DataObject;
global using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
global using OpenFolderDialog = Microsoft.Win32.OpenFolderDialog;
global using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
global using DragDropEffects = System.Windows.DragDropEffects;
global using DragEventArgs = System.Windows.DragEventArgs;
global using IDataObject = System.Windows.IDataObject;
global using KeyEventArgs = System.Windows.Input.KeyEventArgs;
global using Label = System.Windows.Controls.Label;
global using MenuItem = System.Windows.Controls.MenuItem;
global using MessageBox = System.Windows.MessageBox;
global using MouseEventArgs = System.Windows.Input.MouseEventArgs;
global using Pen = System.Windows.Media.Pen;
global using Point = System.Windows.Point;
global using Screen = System.Windows.Forms.Screen;
global using Size = System.Windows.Size;
global using TextBox = System.Windows.Controls.TextBox;
global using UserControl = System.Windows.Controls.UserControl;

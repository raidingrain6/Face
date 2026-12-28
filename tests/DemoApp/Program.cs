// A harmless window for the tests to lock. Arguments: [second] opens a second window too, [noisy] keeps showing itself again.
ApplicationConfiguration.Initialize();
var f = new Form { Text = "Secret notes", Width = 760, Height = 560, StartPosition = FormStartPosition.CenterScreen, BackColor = Color.White };
f.Controls.Add(new Label { Text = "If you can read this, it isn't locked.", Font = new Font("Segoe UI", 18), AutoSize = true, Location = new Point(40, 60) });
if (args.Contains("second")) f.Shown += (_, _) => new Form { Text = "Secret notes 2", Width = 420, Height = 300 }.Show();
if (args.Contains("noisy")) { var t = new System.Windows.Forms.Timer { Interval = 150, Enabled = true }; t.Tick += (_, _) => { f.Hide(); f.Show(); f.Activate(); }; }
Application.Run(f);

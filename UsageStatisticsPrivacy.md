# Usage statistics and privacy

Desktop Frames+ can help you see which shortcuts, frames, and profiles you use most. You can use that information to bring frequently used shortcuts within reach or review frames you rarely open.

## What Desktop Frames+ counts

Go to **Options → Integration & Privacy → Usage statistics** to turn on **Collect usage statistics**. It starts off. Desktop Frames+ keeps a running count of these activities for the last 30 days.

- Launching a shortcut through Desktop Frames+.
- Using a frame, such as selecting a tab or editing a note.
- Switching from one profile to another.

Moving the pointer over a frame, opening the app, automatic roll-up, and background updates leave the counts alone. Commands sent by the CLI also leave the counts alone. A shortcut with zero recorded launches may still be useful, especially if you launch it from elsewhere or only recently turned on tracking.

## Who can see your stats

Detailed stats are protected by Windows and kept on your PC, outside the portable folder and its backups. A new copy in a different folder starts with both switches off and its own empty history. Changes to these switches take effect immediately. Turn off collection to stop recording, or choose **Clear history** to erase the counts already saved. If collection is still on, new uses start building a fresh history.

**Allow CLI to read usage statistics** also starts off. Turn it on separately if you want to let tools connected through the Desktop Frames+ command line read your stats. For example, an assistant can identify which shortcuts you rarely launch and suggest moving them to another tab. Reading the stats leaves your frames and shortcuts as they are.

## What you can share

Choose **Preview shareable summary…**, review the report, and click **Save** to export it. The report shows ranges for how many entries were used and how many total uses were recorded in each category. A category appears once at least five entries in that category have been used. Desktop Frames+ saves the report to the file you choose. Sharing the file is up to you.

The report leaves out shortcut names, frame titles, profile names, file paths, web addresses, launch arguments, note text, exact activity times, and the arrangement of your frames. It has no list of individual shortcuts or frames and cannot be used to rebuild your desktop setup.

If you want advice from an online AI assistant while keeping your setup private, give it the shareable summary. The full command-line connection can separately read workspace details such as frame names and shortcut targets.

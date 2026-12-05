using System.Text;
using MusicBell.Core.Models;
using MusicBell.Core.Services;

Console.OutputEncoding = Encoding.UTF8;
var query = args.Length > 0 ? string.Join(' ', args) : "周杰伦 晴天";
var storage = StorageService.Load();
// 这个测试专门走「模拟点击客户端」那条路，避免内置播放器截胡。
storage.Config.PlaybackMethod = PlaybackMethods.Client;
storage.Config.AutoPlayFirst = true;
storage.Config.OpenNowPlaying = true;
var player = new SongPlayerService(storage);

var notes = new List<string>();
var t0 = DateTime.Now;
var result = await player.PlayAsync(query, null, 0, m =>
{
    notes.Add(m);
    Console.WriteLine("  · " + m);
});
Console.WriteLine($"结果：success={result.Success} method={result.Method} msg={result.Message} 耗时={(DateTime.Now - t0).TotalMilliseconds:F0}ms");
return result.Success ? 0 : 1;

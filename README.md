# ProbablyStolen-Mods

XXY（AstesiaUbica）为《深空当铺：可能是偷的》制作的模组源码。

## 电力总表 · Shop Power Meter

![电力总表蓝闪电电池封面](BatteryBank/preview.png)

把自己店里的电池接入同一个电网。投影仪需要 50 kJ，槽内电池只剩 49 kJ 时，只要全店储备充足，它就能照常工作。

**[在 Steam 创意工坊订阅](https://steamcommunity.com/sharedfiles/filedetails/?id=3854924542)** · [浏览源码](BatteryBank) · [查看版本与兼容性](BatteryBank/manifest.xml)

在游戏的模组菜单中启用并重启。旧档也可以使用。每台设备仍要装一块电池，空电池也能接网。

从 1.1.3 起，买入锁箱后，箱内的电池要等开锁后才会并网。藏在内层箱子或机器里的电池也遵循这条规则。旧版已收取的电量保留在总表中。

| 操作 | 效果 |
| --- | --- |
| 单击商店左下角电量屏 | 打开每日收支图表。绿闪电是昨夜充入量，橙闪电是今晚预计消耗。 |
| 双击交易柜台上的电力总表 | 查看使用说明、手动收电、切换电池显示或准备卸载。 |
| 把电表拖到自己的可充电电池上 | 从总池直充，电池保留这部分电量，直到手动收回。 |

电量和记录保存在各自的存档里。天赋反应堆的储电和容量并入电网，电流转换器单独付费。建议过夜前留足电量，避免同时启用多个接管供电或自动换电的模组。

**卸载**时先双击电表，选择「准备卸载」并确认。正常过一夜，等电量返还、游戏保存成功后再退出并禁用。超出可充容量的部分无法返还。

## 反馈

日常问题可以直接在工坊页面留言。能稳定复现的故障也可以提交 [GitHub Issue](https://github.com/AstesiaUbica/ProbablyStolen-Mods/issues)，请附上游戏版本、模组版本、复现步骤和相关模组。选择一个渠道即可。

## 从源码构建

安装 .NET SDK 并准备一份自己的游戏。项目面向 .NET Framework 4.7.2，使用 C# 9 和游戏自带的 Unity、Harmony 及其他托管程序集。以下示例在仓库根目录运行，路径请换成包含游戏可执行文件的目录。

```powershell
dotnet build BatteryBank/ProbablyStolenBatteryBank.csproj -c Release "-p:GAMEDIR=D:\SteamLibrary\steamapps\common\Probably Stolen"
```

构建完成后，把 `BatteryBank/bin/Release/net472/` 下的 `manifest.xml`、`ProbablyStolenBatteryBank.dll`、`preview.png` 和整个 `Localization/` 文件夹复制到游戏目录下的 `Mods/ProbablyStolenBatteryBank/`。本地版本优先于同 ID 的工坊订阅版。要恢复订阅版，请先退出游戏，再将本地版本移出 `Mods/`。

## English

[Shop Power Meter](https://steamcommunity.com/sharedfiles/filedetails/?id=3854924542) lets devices share stored energy across your shop. Keep a battery in each device, even an empty one. Click the lower-left display for daily charts. Double-click the meter for help, collection and removal, or drag it onto a rechargeable cell to reserve energy for trade.

As of 1.1.3, batteries inside purchased crates stay off the grid until you unlock the crates, including batteries in nested containers and machines. Energy collected by earlier versions stays in the meter.

Before disabling the mod, select **Prepare to uninstall**, confirm, finish the day and wait for the game to save. Energy beyond the available storage capacity cannot be returned.

To build from source, use the command above with `GAMEDIR` set to your own game installation. For support, leave a Workshop comment or file an issue with your game version, mod version and reproduction steps.

## License

本仓库中的原创模组代码和译文采用 [MIT 许可证](LICENSE)。游戏及其资源的权利归原权利人所有。

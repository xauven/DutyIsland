@echo off
chcp 65001 >nul
cd /d "%~dp0publish"
echo 正在启动班级值日灵动岛...
start "" DutyIsland.exe
echo 已启动！灵动岛显示在屏幕顶部中央，鼠标移上去可展开。
echo 托盘图标可打开设置或退出。
timeout /t 3 >nul

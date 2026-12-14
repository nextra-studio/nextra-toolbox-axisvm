@echo off
rem Double-click installer for AxisVM 2027 (C:\AXISVM 27\AddOns).
rem Installed somewhere else? Drag that AddOns folder onto Install-Addons.bat instead.
if not exist "%~dp0Install-Addons.bat" (
    echo Install-Addons.bat must be in the same folder as this file. Extract the whole ZIP first.
    pause
    exit /b 1
)
call "%~dp0Install-Addons.bat" "C:\AXISVM 27\AddOns"

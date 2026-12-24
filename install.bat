@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "irm https://raw.githubusercontent.com/Viking0001/babickaFilms/main/install.ps1 | iex"
if errorlevel 1 pause

@echo off
title Middle Click Fix
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0MiddleClickFix.ps1"
if errorlevel 1 pause

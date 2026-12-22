@echo off
chcp 65001 >nul
title Loja de Racao
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0rodar.ps1" -Testar %*
echo.
pause

@echo off
git -C "%~dp0.." -c "alias.overlap=!perl .githooks/overlap.pl" overlap %*

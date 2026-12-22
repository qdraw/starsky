#!/bin/sh
# Registered as the default http(s) handler so the test can see what the app hands to the system.
echo "$1" >> "$STARSKY_E2E_OPENED"

-- PowerPoint-Steuerung für den Prototyp (Meilenstein 1), getestet mit PowerPoint 16.114.3.
-- Aufruf: osascript ppt.applescript (oder Handler perform aus der App) <befehl> [arg]
--   state            -> "<closed|nopres|editing|show>\t<position>\t<folien>\t<name>\t<pfad>[\t<offene Präsentation>…]"
--   choose <name>    -> diese Präsentation statt der aktiven verwenden (bleibt bis zum nächsten choose)
--   start | stop | next | prev | black | unblack
--   showbounds       -> "links oben rechts unten" des Show-Fensters (globale Koordinaten, oben links)
--   goto N           -> schrittweise (go to slide liefert in der Show Fehler -50)
--   slides           -> je Folie "<nr> <hidden:true|false> <klickschritte>"
--   notes            -> je Folie "### <nr>", dann der Notiztext (Absätze mit \r getrennt)
--   export <pfad.pdf> -> PDF ohne ausgeblendete Folien, Animationen im Endzustand.
--                       Ziel muss im PowerPoint-Container liegen, sonst fragt PowerPoint (Sandbox) per Dialog nach.
-- Nie "repeat with x in <elemente>" verwenden: das hängt PowerPoint auf. Immer per Index.

on showWindow()
	tell application "Microsoft PowerPoint"
		if (count of slide show windows) is 0 then error "Keine Bildschirmpräsentation läuft." number 1001
		return slide show window 1
	end tell
end showWindow

-- Gewählt per "choose"; bleibt im Speicher von NSAppleScript zwischen den Aufrufen erhalten.
-- (Das aktive Fenster lässt sich per AppleScript nicht zuverlässig umschalten.)
property chosen : ""
property activeAtChoice : "" -- wechselt der Nutzer danach in PowerPoint das Fenster, gilt wieder das aktive

-- Vorrang: laufende Show, dann die gewählte, dann die aktive Präsentation.
on currentPresentation()
	tell application "Microsoft PowerPoint"
		if (count of slide show windows) > 0 then return presentation of slide show window 1
		if chosen is not "" and (name of active presentation) is not activeAtChoice then set chosen to ""
		if chosen is not "" then
			repeat with i from 1 to (count of presentations)
				if name of presentation i is chosen then return presentation i
			end repeat
		end if
		return active presentation
	end tell
end currentPresentation

-- Einstieg für osascript (Prototyp/Tests).
on run argv
	return perform(argv)
end run

-- Einstieg für die Mac-App (NSAppleScript ruft diesen Handler auf).
on perform(argv)
	set cmd to item 1 of argv
	if not (application "Microsoft PowerPoint" is running) then
		if cmd is "state" then return "closed" & tab & "0" & tab & "0" & tab & "-" & tab & "-"
		error "PowerPoint läuft nicht." number 1000
	end if
	tell application "Microsoft PowerPoint"
		if (count of presentations) is 0 then
			if cmd is "state" then return "nopres" & tab & "0" & tab & "0" & tab & "-" & tab & "-"
			error "Keine Präsentation geöffnet." number 1002
		end if
		set p to my currentPresentation()

		if cmd is "state" then
			set pos to 0
			set ph to "editing"
			if (count of slide show windows) > 0 then
				set ph to "show"
				set pos to current show position of slideshow view of slide show window 1
			end if
			set res to ph & tab & pos & tab & (count of slides of p) & tab & (name of p) & tab & (full name of p)
			repeat with i from 1 to (count of presentations)
				set res to res & tab & (name of presentation i)
			end repeat
			return res
		else if cmd is "choose" then
			set chosen to item 2 of argv
			set activeAtChoice to name of active presentation
		else if cmd is "start" then
			-- Ohne Referentenansicht schaltet PowerPoint die Bildschirme auf Spiegeln; mit ihr bleiben sie erweitert.
			-- Ändert die Show-Einstellung der Datei (wird nur gespeichert, wenn der Nutzer speichert).
			try -- manche Dateien/Setups (z. B. nur ein Bildschirm, Kiosk-Modus) lehnen das ab: dann ohne starten
				set show with presenter of slide show settings of p to true
			end try
			run slide show (slide show settings of p)
		else if cmd is "stop" then
			exit slide show (slideshow view of my showWindow())
		else if cmd is "next" then
			go to next slide (slideshow view of my showWindow())
		else if cmd is "prev" then
			go to previous slide (slideshow view of my showWindow())
		else if cmd is "goto" then
			-- ponytail: schrittweise, läuft sichtbar durch Folien und Aufbauten; direkter Sprung nur per Tastendruck (Bedienungshilfen)
			set v to slideshow view of my showWindow()
			set dst to (item 2 of argv) as integer
			repeat 500 times
				set cur to current show position of v
				if cur < dst then
					go to next slide v
				else if cur > dst then
					go to previous slide v
				else
					exit repeat
				end if
			end repeat
		else if cmd is "showbounds" then
			-- Fenster der Show in globalen Koordinaten, Ursprung oben links am Hauptbildschirm
			set b to bounds of my showWindow()
			return ((item 1 of b) as integer) & " " & ((item 2 of b) as integer) & " " & ((item 3 of b) as integer) & " " & ((item 4 of b) as integer) as text
		else if cmd is "black" then
			set slide state of (slideshow view of my showWindow()) to slide show state black screen
		else if cmd is "unblack" then
			set slide state of (slideshow view of my showWindow()) to slide show state running
		else if cmd is "slides" then
			set res to ""
			repeat with i from 1 to (count of slides of p)
				set s to slide i of p
				set res to res & i & " " & (hidden of slide show transition of s) & " " & ((print steps of s) - 1) & linefeed
			end repeat
			return res
		else if cmd is "notes" then
			set res to ""
			repeat with i from 1 to (count of slides of p)
				set np to notes page of slide i of p
				set txt to ""
				repeat with k from 1 to (count of shapes of np)
					set sh to shape k of np
					try
						if (placeholder type of sh) is placeholder type body placeholder then
							if (has text frame of sh) and (has text of text frame of sh) then set txt to txt & (content of text range of text frame of sh)
						end if
					end try
				end repeat
				set res to res & "### " & i & linefeed & txt & linefeed
			end repeat
			return res
		else if cmd is "export" then
			save p in POSIX file (item 2 of argv) as save as PDF
		else
			error "Unbekannter Befehl: " & cmd number 1003
		end if
		return "ok"
	end tell
end perform

-- Steuert PowerPoint am Mac, nach Mac/Sources/ppt.applescript der jetzigen App. MacPowerPoint.cs ruft `perform` auf und startet PowerPoint nie.
-- Zum Ausprobieren: osascript powerpoint.applescript <Befehl> [Angaben]
--   state            -> "nopres" oder mit Tabulator getrennt: editing|show, Position, Anzahl, Name, Pfad, running|black|done,
--                       "links oben rechts unten" des Fensters der Show, dann die Namen aller offenen Präsentationen
--   choose <Name>    -> diese Präsentation statt der aktiven verwenden
--   start | stop | next | previous | black | unblack
--   check            -> Fehler, wenn keine Show läuft
--   goto <Nummer>    -> schrittweise, denn "go to slide" lehnt PowerPoint in der Show ab (Fehler -50)
--   slides <Pfad>    -> "<Breite> <Höhe>", dann je Folie "<ausgeblendet> <Klicks>"
--   notes <Pfad> <Nummer>
--   export <Pfad> <Ziel>  -> PDF ohne ausgeblendete Folien, alles Animierte im Endzustand
-- Nie "repeat with x in <Elemente>", das hängt PowerPoint auf. Immer über die Nummer.

property chosen : "" -- bleibt zwischen den Aufrufen erhalten
property activeThen : "" -- wechselt jemand danach das Fenster in PowerPoint, gilt wieder das aktive

on showWindow()
	tell application "Microsoft PowerPoint"
		if (count of slide show windows) is 0 then error "Keine Bildschirmpräsentation läuft." number 1001
		return slide show window 1
	end tell
end showWindow

-- Vorrang: laufende Show, dann die gewählte, dann die aktive Präsentation
on currentDeck()
	tell application "Microsoft PowerPoint"
		if (count of slide show windows) > 0 then return presentation of slide show window 1
		if chosen is not "" and (name of active presentation) is not activeThen then set chosen to ""
		if chosen is not "" then
			repeat with i from 1 to (count of presentations)
				if name of presentation i is chosen then return presentation i
			end repeat
		end if
		return active presentation
	end tell
end currentDeck

on deckAt(target)
	tell application "Microsoft PowerPoint"
		repeat with i from 1 to (count of presentations)
			if full name of presentation i is target then return presentation i
		end repeat
	end tell
	error "Die Präsentation ist nicht mehr offen." number 1004
end deckAt

on run argv
	return perform(argv)
end run

on perform(argv)
	set cmd to item 1 of argv
	if not (application "Microsoft PowerPoint" is running) then error "PowerPoint läuft nicht." number 1000
	-- Ist ein Dialog offen, soll nicht alles minutenlang stehen. Jeder Befehl fragt zuerst etwas ab: Antwortet PowerPoint nicht, kommt der
	-- eigentliche Befehl gar nicht erst an und wirkt auch später nicht.
	with timeout of 3 seconds
		tell application "Microsoft PowerPoint"
			if (count of presentations) is 0 then
				if cmd is "state" then return "nopres"
				error "Keine Präsentation geöffnet." number 1002
			end if

			if cmd is "state" then
				set p to my currentDeck()
				set {phase, pos, mode, frame} to {"editing", 0, "running", ""}
				if (count of slide show windows) > 0 then
					set phase to "show"
					set w to slide show window 1
					set v to slideshow view of w
					set s to slide state of v
					if s is slide show state done then
						set mode to "done"
					else
						if s is slide show state black screen then set mode to "black"
						set pos to current show position of v
					end if
					set b to bounds of w
					set frame to ((item 1 of b) as integer as text) & " " & ((item 2 of b) as integer) & " " & ((item 3 of b) as integer) & " " & ((item 4 of b) as integer)
				end if
				set res to phase & tab & pos & tab & (count of slides of p) & tab & (name of p) & tab & (full name of p) & tab & mode & tab & frame
				repeat with i from 1 to (count of presentations)
					set res to res & tab & (name of presentation i)
				end repeat
				return res
			else if cmd is "choose" then
				set chosen to item 2 of argv
				set activeThen to name of active presentation
			else if cmd is "start" then
				set p to my currentDeck()
				if (count of slide show windows) > 0 then return "ok"
				-- Ohne Referentenansicht spiegelt PowerPoint die Bildschirme, mit ihr bleiben sie erweitert. Das ändert eine Einstellung der
				-- Datei, gespeichert wird sie nur, wenn man selbst speichert.
				try
					set show with presenter of slide show settings of p to true
				end try -- etwa bei nur einem Bildschirm
				with timeout of 20 seconds
					run slide show (slide show settings of p)
				end timeout
				activate
			else if cmd is "stop" then
				exit slide show (slideshow view of my showWindow())
			else if cmd is "next" then
				go to next slide (slideshow view of my showWindow())
			else if cmd is "previous" then
				go to previous slide (slideshow view of my showWindow())
			else if cmd is "black" then
				set slide state of (slideshow view of my showWindow()) to slide show state black screen
			else if cmd is "unblack" then
				set slide state of (slideshow view of my showWindow()) to slide show state running
			else if cmd is "check" then
				my showWindow()
			else if cmd is "goto" then
				set v to slideshow view of my showWindow()
				set target to (item 2 of argv) as integer
				repeat 500 times
					set pos to current show position of v
					if pos < target then
						go to next slide v
					else if pos > target then
						go to previous slide v
					else
						exit repeat
					end if
				end repeat
			else if cmd is "slides" then
				set p to my deckAt(item 2 of argv)
				set m to slide master of p -- "page setup" kennt keine Höhe
				set res to ((width of m) as integer as text) & " " & ((height of m) as integer)
				repeat with i from 1 to (count of slides of p)
					set s to slide i of p
					set res to res & linefeed & (hidden of slide show transition of s) & " " & ((print steps of s) - 1)
				end repeat
				return res
			else if cmd is "notes" then
				set np to notes page of slide ((item 3 of argv) as integer) of my deckAt(item 2 of argv)
				set res to ""
				repeat with k from 1 to (count of shapes of np)
					set sh to shape k of np
					try
						if (placeholder type of sh) is placeholder type body placeholder then
							if (has text frame of sh) and (has text of text frame of sh) then set res to res & (content of text range of text frame of sh)
						end if
					end try -- kein Platzhalter
				end repeat
				return res
			else if cmd is "export" then
				set p to my deckAt(item 2 of argv)
				try
					with timeout of 180 seconds
						save p in POSIX file (item 3 of argv) as save as PDF
					end timeout
				on error number -1712
					error "Die Folienbilder brauchen zu lange." number 1005 -- noch einmal versuchen hielte PowerPoint nur weiter auf
				end try
			else
				error "Unbekannter Befehl: " & cmd number 1003
			end if
			return "ok"
		end tell
	end timeout
end perform

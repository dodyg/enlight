// What the player itself says, in the language of the course. The English text is the name of each phrase, so
// the code reads as the learner would. A language is a column: the compiler refuses a row that lacks one.
// Author text never passes through here.
const languages = ['fr', 'es', 'de', 'pt', 'id', 'ar'] as const;
type Row = readonly [fr: string, es: string, de: string, pt: string, id: string, ar: string];

const table = {
    // The page around the lesson.
    'Menu': ['Menu', 'Menú', 'Menü', 'Menu', 'Menu', 'القائمة'],
    'Course menu': ['Menu du cours', 'Menú del curso', 'Kursmenü', 'Menu do curso', 'Menu kursus', 'قائمة الدورة'],
    'Skip to lesson': ['Aller à la leçon', 'Ir a la lección', 'Zur Lektion springen', 'Ir para a lição', 'Langsung ke pelajaran', 'الانتقال إلى الدرس'],
    'Required activities done': ['Activités obligatoires terminées', 'Actividades obligatorias completadas', 'Erledigte Pflichtaktivitäten', 'Atividades obrigatórias concluídas', 'Aktivitas wajib yang selesai', 'الأنشطة المطلوبة المكتملة'],
    '{0} of {1} required activities done.': ['{0} activités obligatoires terminées sur {1}.', '{0} de {1} actividades obligatorias completadas.', '{0} von {1} Pflichtaktivitäten erledigt.', '{0} de {1} atividades obrigatórias concluídas.', '{0} dari {1} aktivitas wajib selesai.', 'الأنشطة المطلوبة المكتملة: {0} من {1}.'],
    'Course completed.': ['Cours terminé.', 'Curso completado.', 'Kurs abgeschlossen.', 'Curso concluído.', 'Kursus selesai.', 'اكتملت الدورة.'],
    'Course completed, passed.': ['Cours terminé, réussi.', 'Curso completado, aprobado.', 'Kurs abgeschlossen, bestanden.', 'Curso concluído, aprovado.', 'Kursus selesai, lulus.', 'اكتملت الدورة بنجاح.'],
    'Course completed, failed.': ['Cours terminé, non réussi.', 'Curso completado, no aprobado.', 'Kurs abgeschlossen, nicht bestanden.', 'Curso concluído, não aprovado.', 'Kursus selesai, tidak lulus.', 'اكتملت الدورة دون اجتيازها.'],
    '(locked)': ['(verrouillé)', '(bloqueado)', '(gesperrt)', '(bloqueado)', '(terkunci)', '(مقفل)'],
    '(done)': ['(terminé)', '(hecho)', '(erledigt)', '(concluído)', '(selesai)', '(مكتمل)'],
    'Complete {0} to unlock this part.': ['Terminez {0} pour déverrouiller cette partie.', 'Completa {0} para desbloquear esta parte.', 'Schließen Sie {0} ab, um diesen Teil freizuschalten.', 'Conclua {0} para desbloquear esta parte.', 'Selesaikan {0} untuk membuka bagian ini.', 'أكمل {0} لفتح هذا الجزء.'],
    'Go to {0}': ['Aller à {0}', 'Ir a {0}', 'Gehe zu {0}', 'Ir para {0}', 'Buka {0}', 'الانتقال إلى {0}'],
    'Previous': ['Précédent', 'Anterior', 'Zurück', 'Anterior', 'Sebelumnya', 'السابق'],
    'Next': ['Suivant', 'Siguiente', 'Weiter', 'Próximo', 'Berikutnya', 'التالي'],
    'Continue': ['Continuer', 'Continuar', 'Fortfahren', 'Continuar', 'Lanjutkan', 'متابعة'],
    'Close': ['Fermer', 'Cerrar', 'Schließen', 'Fechar', 'Tutup', 'إغلاق'],
    'Retry': ['Réessayer', 'Reintentar', 'Erneut versuchen', 'Tentar novamente', 'Coba lagi', 'إعادة المحاولة'],
    'Exit': ['Quitter', 'Salir', 'Beenden', 'Sair', 'Keluar', 'خروج'],
    'Save and exit': ['Enregistrer et quitter', 'Guardar y salir', 'Speichern und beenden', 'Salvar e sair', 'Simpan dan keluar', 'حفظ وخروج'],
    'Start again': ['Recommencer', 'Empezar de nuevo', 'Neu beginnen', 'Começar de novo', 'Mulai lagi', 'البدء من جديد'],
    'This course has been updated': ['Ce cours a été mis à jour', 'Este curso se ha actualizado', 'Dieser Kurs wurde aktualisiert', 'Este curso foi atualizado', 'Kursus ini telah diperbarui', 'تم تحديث هذه الدورة'],
    'Your saved progress is from an earlier version. Continue with what still applies, or start again.': ['Votre progression enregistrée provient d’une version antérieure. Continuez avec ce qui reste valable, ou recommencez.', 'Tu progreso guardado es de una versión anterior. Continúa con lo que sigue siendo válido o empieza de nuevo.', 'Ihr gespeicherter Fortschritt stammt aus einer früheren Version. Fahren Sie mit dem fort, was noch gilt, oder beginnen Sie neu.', 'Seu progresso salvo é de uma versão anterior. Continue com o que ainda é válido ou comece de novo.', 'Kemajuan yang tersimpan berasal dari versi sebelumnya. Lanjutkan dengan yang masih berlaku, atau mulai lagi.', 'تقدّمك المحفوظ من إصدار سابق. تابع بما لا يزال صالحًا أو ابدأ من جديد.'],
    'Continue with saved progress': ['Continuer avec la progression enregistrée', 'Continuar con el progreso guardado', 'Mit gespeichertem Fortschritt fortfahren', 'Continuar com o progresso salvo', 'Lanjutkan dengan kemajuan tersimpan', 'المتابعة بالتقدّم المحفوظ'],
    'This course cannot be shown.': ['Ce cours ne peut pas être affiché.', 'Este curso no se puede mostrar.', 'Dieser Kurs kann nicht angezeigt werden.', 'Este curso não pode ser exibido.', 'Kursus ini tidak dapat ditampilkan.', 'لا يمكن عرض هذه الدورة.'],

    // The certificate.
    'Your name': ['Votre nom', 'Tu nombre', 'Ihr Name', 'Seu nome', 'Nama Anda', 'اسمك'],
    'Certificate of completion': ['Certificat de réussite', 'Certificado de finalización', 'Teilnahmebescheinigung', 'Certificado de conclusão', 'Sertifikat penyelesaian', 'شهادة إتمام'],
    'Made on this device. It is not a verified record of your learning system.': ['Créé sur cet appareil. Ce n’est pas un document vérifié par votre plateforme de formation.', 'Creado en este dispositivo. No es un registro verificado de tu sistema de aprendizaje.', 'Auf diesem Gerät erstellt. Dies ist kein geprüfter Nachweis Ihres Lernsystems.', 'Criado neste dispositivo. Não é um registro verificado do seu sistema de aprendizagem.', 'Dibuat di perangkat ini. Ini bukan catatan terverifikasi dari sistem pembelajaran Anda.', 'أُنشئت على هذا الجهاز، وليست سجلًا موثّقًا من نظام التعلّم.'],
    'Print certificate': ['Imprimer le certificat', 'Imprimir el certificado', 'Bescheinigung drucken', 'Imprimir certificado', 'Cetak sertifikat', 'طباعة الشهادة'],
    'Completed {0}': ['Terminé le {0}', 'Completado el {0}', 'Abgeschlossen am {0}', 'Concluído em {0}', 'Selesai pada {0}', 'اكتملت في {0}'],
    'Completed {0} with a score of {1}%': ['Terminé le {0} avec un score de {1} %', 'Completado el {0} con una puntuación del {1} %', 'Abgeschlossen am {0} mit {1} %', 'Concluído em {0} com pontuação de {1}%', 'Selesai pada {0} dengan nilai {1}%', 'اكتملت في {0} بنتيجة {1}%'],

    // Completing an activity.
    'Mark as done': ['Marquer comme terminé', 'Marcar como hecho', 'Als erledigt markieren', 'Marcar como concluído', 'Tandai selesai', 'وضع علامة مكتمل'],
    'Completed': ['Terminé', 'Completado', 'Abgeschlossen', 'Concluído', 'Selesai', 'مكتمل'],
    'Answer the questions in the video to complete this.': ['Répondez aux questions de la vidéo pour terminer.', 'Responde a las preguntas del vídeo para completar esto.', 'Beantworten Sie die Fragen im Video, um dies abzuschließen.', 'Responda às perguntas do vídeo para concluir.', 'Jawab pertanyaan dalam video untuk menyelesaikan ini.', 'أجب عن أسئلة الفيديو لإكمال هذا النشاط.'],
    'Turn every card to complete this.': ['Retournez toutes les cartes pour terminer.', 'Da la vuelta a todas las tarjetas para completar esto.', 'Drehen Sie alle Karten um, um dies abzuschließen.', 'Vire todos os cartões para concluir.', 'Balik semua kartu untuk menyelesaikan ini.', 'اقلب كل البطاقات لإكمال هذا النشاط.'],
    'Play the video to the end to complete this.': ['Regardez la vidéo jusqu’à la fin pour terminer.', 'Reproduce el vídeo hasta el final para completar esto.', 'Spielen Sie das Video bis zum Ende ab, um dies abzuschließen.', 'Reproduza o vídeo até o fim para concluir.', 'Putar video sampai selesai untuk menyelesaikan ini.', 'شغّل الفيديو حتى نهايته لإكمال هذا النشاط.'],
    'Play the audio to the end to complete this.': ['Écoutez l’audio jusqu’à la fin pour terminer.', 'Reproduce el audio hasta el final para completar esto.', 'Spielen Sie die Audiodatei bis zum Ende ab, um dies abzuschließen.', 'Reproduza o áudio até o fim para concluir.', 'Putar audio sampai selesai untuk menyelesaikan ini.', 'شغّل الصوت حتى نهايته لإكمال هذا النشاط.'],
    'Visit every tab to complete this.': ['Ouvrez tous les onglets pour terminer.', 'Visita todas las pestañas para completar esto.', 'Öffnen Sie alle Registerkarten, um dies abzuschließen.', 'Abra todas as abas para concluir.', 'Buka semua tab untuk menyelesaikan ini.', 'افتح كل علامات التبويب لإكمال هذا النشاط.'],
    'Open every section to complete this.': ['Ouvrez toutes les sections pour terminer.', 'Abre todas las secciones para completar esto.', 'Öffnen Sie alle Abschnitte, um dies abzuschließen.', 'Abra todas as seções para concluir.', 'Buka semua bagian untuk menyelesaikan ini.', 'افتح كل الأقسام لإكمال هذا النشاط.'],

    // Questions.
    'Choose every correct answer.': ['Choisissez toutes les bonnes réponses.', 'Elige todas las respuestas correctas.', 'Wählen Sie alle richtigen Antworten.', 'Escolha todas as respostas corretas.', 'Pilih semua jawaban yang benar.', 'اختر كل الإجابات الصحيحة.'],
    'Choose one answer.': ['Choisissez une réponse.', 'Elige una respuesta.', 'Wählen Sie eine Antwort.', 'Escolha uma resposta.', 'Pilih satu jawaban.', 'اختر إجابة واحدة.'],
    'Graded.': ['Noté.', 'Puntuable.', 'Wird bewertet.', 'Vale nota.', 'Dinilai.', 'تُحتسب في الدرجة.'],
    'Practice, not graded.': ['Entraînement, non noté.', 'Práctica, no puntuable.', 'Übung, wird nicht bewertet.', 'Prática, não vale nota.', 'Latihan, tidak dinilai.', 'تدريب، لا يُحتسب في الدرجة.'],
    'Check answer': ['Vérifier la réponse', 'Comprobar respuesta', 'Antwort prüfen', 'Verificar resposta', 'Periksa jawaban', 'تحقّق من الإجابة'],
    'Try again': ['Réessayer', 'Intentar de nuevo', 'Noch einmal versuchen', 'Tentar de novo', 'Coba lagi', 'حاول مرة أخرى'],
    'Correct.': ['Correct.', 'Correcto.', 'Richtig.', 'Correto.', 'Benar.', 'صحيح.'],
    'Not correct.': ['Incorrect.', 'Incorrecto.', 'Nicht richtig.', 'Incorreto.', 'Belum benar.', 'غير صحيح.'],
    'Not correct. You can try again.': ['Incorrect. Vous pouvez réessayer.', 'Incorrecto. Puedes intentarlo de nuevo.', 'Nicht richtig. Sie können es noch einmal versuchen.', 'Incorreto. Você pode tentar de novo.', 'Belum benar. Anda dapat mencoba lagi.', 'غير صحيح. يمكنك المحاولة مرة أخرى.'],
    'Show a hint': ['Afficher un indice', 'Mostrar una pista', 'Hinweis anzeigen', 'Mostrar uma dica', 'Tampilkan petunjuk', 'إظهار تلميح'],
    'Choose…': ['Choisir…', 'Elegir…', 'Auswählen …', 'Escolher…', 'Pilih…', 'اختر…'],
    'Answer each statement. There are no wrong answers.': ['Répondez à chaque affirmation. Il n’y a pas de mauvaise réponse.', 'Responde a cada afirmación. No hay respuestas incorrectas.', 'Beantworten Sie jede Aussage. Es gibt keine falschen Antworten.', 'Responda a cada afirmação. Não há respostas erradas.', 'Tanggapi setiap pernyataan. Tidak ada jawaban yang salah.', 'أجب عن كل عبارة. لا توجد إجابات خاطئة.'],
    'Type a number.': ['Saisissez un nombre.', 'Escribe un número.', 'Geben Sie eine Zahl ein.', 'Digite um número.', 'Ketik angka.', 'اكتب رقمًا.'],
    'Type your answer.': ['Saisissez votre réponse.', 'Escribe tu respuesta.', 'Geben Sie Ihre Antwort ein.', 'Digite sua resposta.', 'Ketik jawaban Anda.', 'اكتب إجابتك.'],
    'Your answer': ['Votre réponse', 'Tu respuesta', 'Ihre Antwort', 'Sua resposta', 'Jawaban Anda', 'إجابتك'],
    'Fill in every gap.': ['Complétez tous les blancs.', 'Completa todos los espacios.', 'Füllen Sie alle Lücken aus.', 'Preencha todas as lacunas.', 'Isi semua bagian yang kosong.', 'املأ كل الفراغات.'],
    'Gap {0}': ['Blanc {0}', 'Espacio {0}', 'Lücke {0}', 'Lacuna {0}', 'Isian {0}', 'الفراغ {0}'],
    'Choose an answer for each.': ['Choisissez une réponse pour chaque élément.', 'Elige una respuesta para cada elemento.', 'Wählen Sie für jedes Element eine Antwort.', 'Escolha uma resposta para cada item.', 'Pilih satu jawaban untuk setiap butir.', 'اختر إجابة لكل عنصر.'],
    'Move the steps into order.': ['Remettez les étapes dans l’ordre.', 'Ordena los pasos.', 'Bringen Sie die Schritte in die richtige Reihenfolge.', 'Coloque as etapas em ordem.', 'Urutkan langkah-langkahnya.', 'رتّب الخطوات.'],
    '{0}: now step {1} of {2}.': ['{0} : maintenant étape {1} sur {2}.', '{0}: ahora es el paso {1} de {2}.', '{0}: jetzt Schritt {1} von {2}.', '{0}: agora é a etapa {1} de {2}.', '{0}: sekarang langkah {1} dari {2}.', '{0}: أصبحت الخطوة {1} من {2}.'],
    'Move up: {0}': ['Monter : {0}', 'Subir: {0}', 'Nach oben: {0}', 'Mover para cima: {0}', 'Pindahkan ke atas: {0}', 'نقل لأعلى: {0}'],
    'Move down: {0}': ['Descendre : {0}', 'Bajar: {0}', 'Nach unten: {0}', 'Mover para baixo: {0}', 'Pindahkan ke bawah: {0}', 'نقل لأسفل: {0}'],
    'Choose the place in the picture, or from the list.': ['Choisissez l’endroit sur l’image ou dans la liste.', 'Elige el lugar en la imagen o en la lista.', 'Wählen Sie die Stelle im Bild oder in der Liste.', 'Escolha o local na imagem ou na lista.', 'Pilih tempat pada gambar atau dari daftar.', 'اختر المكان في الصورة أو من القائمة.'],
    'Place {0}: {1}': ['Endroit {0} : {1}', 'Lugar {0}: {1}', 'Stelle {0}: {1}', 'Local {0}: {1}', 'Tempat {0}: {1}', 'المكان {0}: {1}'],
    'Send answers': ['Envoyer les réponses', 'Enviar respuestas', 'Antworten senden', 'Enviar respostas', 'Kirim jawaban', 'إرسال الإجابات'],
    'Thank you. Your answers are recorded.': ['Merci. Vos réponses sont enregistrées.', 'Gracias. Tus respuestas se han registrado.', 'Danke. Ihre Antworten wurden erfasst.', 'Obrigado. Suas respostas foram registradas.', 'Terima kasih. Jawaban Anda telah dicatat.', 'شكرًا لك. تم تسجيل إجاباتك.'],

    // The assessment.
    'Assessment': ['Évaluation', 'Evaluación', 'Prüfung', 'Avaliação', 'Penilaian', 'التقييم'],
    'Start the assessment': ['Commencer l’évaluation', 'Empezar la evaluación', 'Prüfung starten', 'Iniciar a avaliação', 'Mulai penilaian', 'بدء التقييم'],
    'I need extra time (half as much again)': ['J’ai besoin de temps supplémentaire (la moitié en plus)', 'Necesito más tiempo (la mitad más)', 'Ich brauche mehr Zeit (die Hälfte zusätzlich)', 'Preciso de mais tempo (metade a mais)', 'Saya perlu waktu tambahan (setengahnya lagi)', 'أحتاج إلى وقت إضافي (بزيادة النصف)'],
    'Submit answers': ['Valider les réponses', 'Entregar respuestas', 'Antworten abgeben', 'Entregar respostas', 'Serahkan jawaban', 'تسليم الإجابات'],
    'You scored {0} ({1} of {2}).': ['Votre score est de {0} ({1} sur {2}).', 'Has obtenido {0} ({1} de {2}).', 'Sie haben {0} erreicht ({1} von {2}).', 'Você obteve {0} ({1} de {2}).', 'Nilai Anda {0} ({1} dari {2}).', 'نتيجتك {0} ({1} من {2}).'],
    'The pass mark is {0}%.': ['Le seuil de réussite est de {0} %.', 'La nota para aprobar es {0} %.', 'Zum Bestehen sind {0} % nötig.', 'A nota mínima é {0}%.', 'Nilai kelulusan {0}%.', 'درجة النجاح {0}%.'],
    'Passed.': ['Réussi.', 'Aprobado.', 'Bestanden.', 'Aprovado.', 'Lulus.', 'ناجح.'],
    'Not passed.': ['Non réussi.', 'No aprobado.', 'Nicht bestanden.', 'Não aprovado.', 'Tidak lulus.', 'لم يتم الاجتياز.'],
    'Best score {0}.': ['Meilleur score : {0}.', 'Mejor puntuación: {0}.', 'Bestes Ergebnis: {0}.', 'Melhor pontuação: {0}.', 'Nilai terbaik {0}.', 'أفضل نتيجة {0}.'],
    'No submissions left.': ['Plus aucun essai.', 'No quedan intentos.', 'Keine Abgaben mehr übrig.', 'Nenhuma tentativa restante.', 'Tidak ada kesempatan tersisa.', 'لا توجد محاولات متبقية.'],
    '1 submission left.': ['1 essai restant.', 'Queda 1 intento.', 'Noch 1 Abgabe übrig.', '1 tentativa restante.', '1 kesempatan tersisa.', 'تبقّت محاولة واحدة.'],
    '{0} submissions left.': ['{0} essais restants.', 'Quedan {0} intentos.', 'Noch {0} Abgaben übrig.', '{0} tentativas restantes.', '{0} kesempatan tersisa.', 'المحاولات المتبقية: {0}.'],
    'Other required activities are still to do.': ['D’autres activités obligatoires restent à faire.', 'Aún quedan otras actividades obligatorias.', 'Weitere Pflichtaktivitäten sind noch offen.', 'Ainda há outras atividades obrigatórias a fazer.', 'Masih ada aktivitas wajib lain yang harus dikerjakan.', 'لا تزال هناك أنشطة مطلوبة أخرى.'],
    '{0} of {1} graded questions answered.': ['{0} questions notées sur {1} ont une réponse.', '{0} de {1} preguntas puntuables respondidas.', '{0} von {1} bewerteten Fragen beantwortet.', '{0} de {1} perguntas que valem nota respondidas.', '{0} dari {1} pertanyaan yang dinilai sudah dijawab.', 'الأسئلة المحتسبة التي أُجيب عنها: {0} من {1}.'],
    'You have {0} minutes once you start.': ['Vous disposez de {0} minutes dès que vous commencez.', 'Tienes {0} minutos desde que empieces.', 'Nach dem Start haben Sie {0} Minuten Zeit.', 'Você tem {0} minutos a partir do início.', 'Anda punya {0} menit setelah mulai.', 'الوقت المتاح بعد البدء: {0} دقيقة.'],
    'Time left {0}. Unanswered questions count as wrong when it ends.': ['Temps restant : {0}. Les questions sans réponse comptent comme fausses à la fin.', 'Tiempo restante: {0}. Al terminar, las preguntas sin responder cuentan como incorrectas.', 'Verbleibende Zeit: {0}. Unbeantwortete Fragen zählen am Ende als falsch.', 'Tempo restante: {0}. Ao terminar, perguntas sem resposta contam como erradas.', 'Sisa waktu {0}. Pertanyaan yang belum dijawab dianggap salah saat waktu habis.', 'الوقت المتبقي {0}. تُعد الأسئلة غير المجابة خاطئة عند انتهائه.'],

    // Media, cards and video stops.
    'Captions': ['Sous-titres', 'Subtítulos', 'Untertitel', 'Legendas', 'Teks video', 'ترجمة نصية'],
    'Transcript': ['Transcription', 'Transcripción', 'Transkript', 'Transcrição', 'Transkrip', 'النص المكتوب'],
    'Video stop': ['Arrêt de la vidéo', 'Pausa del vídeo', 'Videostopp', 'Parada do vídeo', 'Jeda video', 'توقف الفيديو'],
    'Question': ['Question', 'Pregunta', 'Frage', 'Pergunta', 'Pertanyaan', 'سؤال'],
    'Note': ['Remarque', 'Nota', 'Hinweis', 'Nota', 'Catatan', 'ملاحظة'],
    'Link': ['Lien', 'Enlace', 'Link', 'Link', 'Tautan', 'رابط'],
    '(answered)': ['(répondu)', '(respondida)', '(beantwortet)', '(respondida)', '(sudah dijawab)', '(تمت الإجابة)'],
    '(seen)': ['(vu)', '(visto)', '(gesehen)', '(visto)', '(sudah dilihat)', '(تمت المشاهدة)'],
    'Turn card': ['Retourner la carte', 'Dar la vuelta a la tarjeta', 'Karte umdrehen', 'Virar o cartão', 'Balik kartu', 'قلب البطاقة'],
    'Show the front': ['Afficher le recto', 'Mostrar el anverso', 'Vorderseite anzeigen', 'Mostrar a frente', 'Tampilkan sisi depan', 'إظهار الوجه الأمامي'],
    'I knew it': ['Je le savais', 'Lo sabía', 'Gewusst', 'Eu sabia', 'Saya tahu', 'كنت أعرفها'],
    'See again': ['À revoir', 'Ver otra vez', 'Noch einmal ansehen', 'Ver de novo', 'Lihat lagi', 'مراجعة لاحقًا'],
    'Only cards to see again': ['Seulement les cartes à revoir', 'Solo las tarjetas por repasar', 'Nur Karten zum Wiederholen', 'Somente os cartões a rever', 'Hanya kartu yang perlu dilihat lagi', 'البطاقات المطلوب مراجعتها فقط'],
    'Card {0} of {1}': ['Carte {0} sur {1}', 'Tarjeta {0} de {1}', 'Karte {0} von {1}', 'Cartão {0} de {1}', 'Kartu {0} dari {1}', 'البطاقة {0} من {1}'],
    '{0} of {1} known.': ['{0} sur {1} connues.', '{0} de {1} sabidas.', '{0} von {1} gewusst.', '{0} de {1} conhecidos.', '{0} dari {1} sudah diketahui.', 'البطاقات المعروفة: {0} من {1}.'],
    'Previous card': ['Carte précédente', 'Tarjeta anterior', 'Vorherige Karte', 'Cartão anterior', 'Kartu sebelumnya', 'البطاقة السابقة'],
    'Next card': ['Carte suivante', 'Tarjeta siguiente', 'Nächste Karte', 'Próximo cartão', 'Kartu berikutnya', 'البطاقة التالية'],

    // Processes, carousels and scenarios.
    'Step {0} of {1}': ['Étape {0} sur {1}', 'Paso {0} de {1}', 'Schritt {0} von {1}', 'Etapa {0} de {1}', 'Langkah {0} dari {1}', 'الخطوة {0} من {1}'],
    'Item {0} of {1}': ['Élément {0} sur {1}', 'Elemento {0} de {1}', 'Element {0} von {1}', 'Item {0} de {1}', 'Butir {0} dari {1}', 'العنصر {0} من {1}'],
    'Back': ['Retour', 'Atrás', 'Zurück', 'Voltar', 'Kembali', 'رجوع'],
    'Next step': ['Étape suivante', 'Paso siguiente', 'Nächster Schritt', 'Próxima etapa', 'Langkah berikutnya', 'الخطوة التالية'],
    'The end.': ['Fin.', 'Fin.', 'Ende.', 'Fim.', 'Selesai.', 'النهاية.'],
    'Start the scenario again': ['Recommencer le scénario', 'Empezar el escenario de nuevo', 'Szenario neu beginnen', 'Recomeçar o cenário', 'Mulai lagi skenario', 'بدء السيناريو من جديد'],

    // Interactive components.
    'Compare images': ['Comparer les images', 'Comparar imágenes', 'Bilder vergleichen', 'Comparar imagens', 'Bandingkan gambar', 'مقارنة الصور'],
    '{0} of {1} downloads requested': ['{0} téléchargements demandés sur {1}', '{0} de {1} descargas solicitadas', '{0} von {1} Downloads angefordert', '{0} de {1} downloads solicitados', '{0} dari {1} unduhan diminta', 'التنزيلات المطلوبة: {0} من {1}'],
    '{0} of {1} tasks checked': ['{0} tâches cochées sur {1}', '{0} de {1} tareas marcadas', '{0} von {1} Aufgaben abgehakt', '{0} de {1} tarefas marcadas', '{0} dari {1} tugas dicentang', 'المهام المحددة: {0} من {1}'],
    '{0} of {1} cards revealed': ['{0} cartes révélées sur {1}', '{0} de {1} tarjetas descubiertas', '{0} von {1} Karten aufgedeckt', '{0} de {1} cartões revelados', '{0} dari {1} kartu dibuka', 'البطاقات المكشوفة: {0} من {1}'],
    '{0} of {1} points explored': ['{0} points explorés sur {1}', '{0} de {1} puntos explorados', '{0} von {1} Punkten angesehen', '{0} de {1} pontos explorados', '{0} dari {1} titik dijelajahi', 'النقاط المستكشفة: {0} من {1}'],
    '{0} of {1} nodes explored': ['{0} nœuds explorés sur {1}', '{0} de {1} nodos explorados', '{0} von {1} Knoten angesehen', '{0} de {1} nós explorados', '{0} dari {1} simpul dijelajahi', 'العُقد المستكشفة: {0} من {1}'],
    'Destination for {0}': ['Destination de {0}', 'Destino de {0}', 'Ziel für {0}', 'Destino de {0}', 'Tujuan untuk {0}', 'وجهة {0}'],
    'Choose a zone': ['Choisir une zone', 'Elige una zona', 'Zone auswählen', 'Escolha uma zona', 'Pilih zona', 'اختر منطقة'],
    'Drag each item to its zone or choose a destination.': ['Faites glisser chaque élément vers sa zone ou choisissez une destination.', 'Arrastra cada elemento a su zona o elige un destino.', 'Ziehen Sie jedes Element in seine Zone oder wählen Sie ein Ziel.', 'Arraste cada item para sua zona ou escolha um destino.', 'Seret setiap butir ke zonanya atau pilih tujuan.', 'اسحب كل عنصر إلى منطقته أو اختر وجهة.'],
    '{0} of {1} placed': ['{0} placés sur {1}', '{0} de {1} colocados', '{0} von {1} zugeordnet', '{0} de {1} posicionados', '{0} dari {1} ditempatkan', 'العناصر الموضوعة: {0} من {1}'],
    'All items are in the correct zones.': ['Tous les éléments sont dans la bonne zone.', 'Todos los elementos están en la zona correcta.', 'Alle Elemente sind in der richtigen Zone.', 'Todos os itens estão nas zonas corretas.', 'Semua butir berada di zona yang benar.', 'كل العناصر في مناطقها الصحيحة.'],
    '{0} correct. Try moving another item.': ['{0} corrects. Essayez de déplacer un autre élément.', '{0} correctos. Prueba a mover otro elemento.', '{0} richtig. Verschieben Sie ein weiteres Element.', '{0} corretos. Tente mover outro item.', '{0} benar. Coba pindahkan butir lain.', 'الصحيح: {0}. جرّب نقل عنصر آخر.'],
    'Move up': ['Monter', 'Subir', 'Nach oben', 'Mover para cima', 'Pindah ke atas', 'نقل لأعلى'],
    'Move down': ['Descendre', 'Bajar', 'Nach unten', 'Mover para baixo', 'Pindah ke bawah', 'نقل لأسفل'],
    'Move {0} up': ['Monter {0}', 'Subir {0}', '{0} nach oben', 'Mover {0} para cima', 'Pindahkan {0} ke atas', 'نقل {0} لأعلى'],
    'Move {0} down': ['Descendre {0}', 'Bajar {0}', '{0} nach unten', 'Mover {0} para baixo', 'Pindahkan {0} ke bawah', 'نقل {0} لأسفل'],
    'Move the pictures into the correct order.': ['Mettez les images dans le bon ordre.', 'Coloca las imágenes en el orden correcto.', 'Bringen Sie die Bilder in die richtige Reihenfolge.', 'Coloque as imagens na ordem correta.', 'Susun gambar dalam urutan yang benar.', 'رتّب الصور بالترتيب الصحيح.'],
    'Correct order.': ['Ordre correct.', 'Orden correcto.', 'Richtige Reihenfolge.', 'Ordem correta.', 'Urutan benar.', 'الترتيب صحيح.'],
    'Current order: {0}. Keep arranging.': ['Ordre actuel : {0}. Continuez.', 'Orden actual: {0}. Sigue ordenando.', 'Aktuelle Reihenfolge: {0}. Ordnen Sie weiter.', 'Ordem atual: {0}. Continue organizando.', 'Urutan saat ini: {0}. Teruskan menyusun.', 'الترتيب الحالي: {0}. واصل الترتيب.'],
    'From {0} to {1}': ['De {0} à {1}', 'De {0} a {1}', 'Von {0} zu {1}', 'De {0} para {1}', 'Dari {0} ke {1}', 'من {0} إلى {1}'],
    'Label': ['Libellé', 'Etiqueta', 'Beschriftung', 'Rótulo', 'Label', 'التسمية'],
    'Value': ['Valeur', 'Valor', 'Wert', 'Valor', 'Nilai', 'القيمة'],
    'Annotation': ['Annotation', 'Anotación', 'Anmerkung', 'Anotação', 'Anotasi', 'التعليق'],
    'Data table': ['Tableau de données', 'Tabla de datos', 'Datentabelle', 'Tabela de dados', 'Tabel data', 'جدول البيانات'],

    // Formatted text.
    'Tip': ['Conseil', 'Consejo', 'Tipp', 'Dica', 'Tips', 'نصيحة'],
    'Important': ['Important', 'Importante', 'Wichtig', 'Importante', 'Penting', 'مهم'],
    'Warning': ['Avertissement', 'Advertencia', 'Warnung', 'Aviso', 'Peringatan', 'تحذير'],
    'Caution': ['Attention', 'Precaución', 'Vorsicht', 'Cuidado', 'Hati-hati', 'تنبيه'],
    'Done:': ['Fait :', 'Hecho:', 'Erledigt:', 'Feito:', 'Selesai:', 'تم:'],
    'To do:': ['À faire :', 'Por hacer:', 'Zu erledigen:', 'A fazer:', 'Belum selesai:', 'للتنفيذ:'],
    'Table': ['Tableau', 'Tabla', 'Tabelle', 'Tabela', 'Tabel', 'جدول'],
    'Footnotes': ['Notes de bas de page', 'Notas al pie', 'Fußnoten', 'Notas de rodapé', 'Catatan kaki', 'الحواشي'],
    'Footnote {0}': ['Note {0}', 'Nota al pie {0}', 'Fußnote {0}', 'Nota de rodapé {0}', 'Catatan kaki {0}', 'الحاشية {0}'],
    'Back to the text of footnote {0}': ['Retour au texte de la note {0}', 'Volver al texto de la nota {0}', 'Zurück zum Text der Fußnote {0}', 'Voltar ao texto da nota {0}', 'Kembali ke teks catatan kaki {0}', 'العودة إلى نص الحاشية {0}'],

    // Search, bookmarks and notes.
    'Tools': ['Outils', 'Herramientas', 'Werkzeuge', 'Ferramentas', 'Alat', 'الأدوات'],
    'Learner tools': ['Outils de l’apprenant', 'Herramientas del alumno', 'Lernwerkzeuge', 'Ferramentas do aluno', 'Alat peserta', 'أدوات المتعلّم'],
    'Close tools': ['Fermer les outils', 'Cerrar herramientas', 'Werkzeuge schließen', 'Fechar ferramentas', 'Tutup alat', 'إغلاق الأدوات'],
    'Search the course': ['Rechercher dans le cours', 'Buscar en el curso', 'Kurs durchsuchen', 'Pesquisar no curso', 'Cari di kursus', 'البحث في الدورة'],
    'Your note on this lesson': ['Votre note sur cette leçon', 'Tu nota sobre esta lección', 'Ihre Notiz zu dieser Lektion', 'Sua anotação sobre esta lição', 'Catatan Anda tentang pelajaran ini', 'ملاحظتك على هذا الدرس'],
    'Bookmark this lesson': ['Ajouter un signet à cette leçon', 'Marcar esta lección', 'Lesezeichen für diese Lektion setzen', 'Adicionar esta lição aos favoritos', 'Tandai pelajaran ini', 'إضافة إشارة مرجعية لهذا الدرس'],
    'Remove this bookmark': ['Supprimer ce signet', 'Quitar este marcador', 'Dieses Lesezeichen entfernen', 'Remover dos favoritos', 'Hapus penanda ini', 'إزالة هذه الإشارة المرجعية'],
    'Bookmarks and notes stay in this browser. Your learning system does not receive them.': ['Les signets et les notes restent dans ce navigateur. Votre plateforme de formation ne les reçoit pas.', 'Los marcadores y las notas se quedan en este navegador. Tu sistema de aprendizaje no los recibe.', 'Lesezeichen und Notizen bleiben in diesem Browser. Ihr Lernsystem erhält sie nicht.', 'Os favoritos e as anotações ficam neste navegador. Seu sistema de aprendizagem não os recebe.', 'Penanda dan catatan tetap di peramban ini. Sistem pembelajaran Anda tidak menerimanya.', 'تبقى الإشارات المرجعية والملاحظات في هذا المتصفح، ولا يتلقاها نظام التعلّم.'],
    'This browser does not keep data here. Bookmarks and notes last until you close the page.': ['Ce navigateur ne conserve pas de données ici. Les signets et les notes disparaissent à la fermeture de la page.', 'Este navegador no guarda datos aquí. Los marcadores y las notas duran hasta que cierres la página.', 'Dieser Browser speichert hier keine Daten. Lesezeichen und Notizen bleiben, bis Sie die Seite schließen.', 'Este navegador não guarda dados aqui. Os favoritos e as anotações duram até você fechar a página.', 'Peramban ini tidak menyimpan data di sini. Penanda dan catatan bertahan sampai Anda menutup halaman.', 'لا يحفظ هذا المتصفح البيانات هنا. تبقى الإشارات المرجعية والملاحظات حتى تغلق الصفحة.'],

    // Saving and the learning system.
    'Tracking messages': ['Messages de suivi', 'Mensajes de seguimiento', 'Meldungen zur Erfassung', 'Mensagens de acompanhamento', 'Pesan pelacakan', 'رسائل المتابعة'],
    'Progress saved.': ['Progression enregistrée.', 'Progreso guardado.', 'Fortschritt gespeichert.', 'Progresso salvo.', 'Kemajuan tersimpan.', 'تم حفظ التقدّم.'],
    'Progress may not be saved.': ['La progression n’est peut-être pas enregistrée.', 'Es posible que el progreso no se haya guardado.', 'Der Fortschritt wurde möglicherweise nicht gespeichert.', 'O progresso pode não ter sido salvo.', 'Kemajuan mungkin belum tersimpan.', 'ربما لم يُحفظ التقدّم.'],
    'Not saved yet.': ['Pas encore enregistré.', 'Aún no se ha guardado.', 'Noch nicht gespeichert.', 'Ainda não salvo.', 'Belum disimpan.', 'لم يُحفظ بعد.'],
    'Review: nothing is recorded.': ['Consultation : rien n’est enregistré.', 'Repaso: no se registra nada.', 'Ansicht: Es wird nichts aufgezeichnet.', 'Revisão: nada é registrado.', 'Tinjauan: tidak ada yang dicatat.', 'مراجعة: لا يُسجَّل أي شيء.'],
    'You can close this window.': ['Vous pouvez fermer cette fenêtre.', 'Puedes cerrar esta ventana.', 'Sie können dieses Fenster schließen.', 'Você pode fechar esta janela.', 'Anda dapat menutup jendela ini.', 'يمكنك إغلاق هذه النافذة.'],
    'Saved. You can close this window.': ['Enregistré. Vous pouvez fermer cette fenêtre.', 'Guardado. Puedes cerrar esta ventana.', 'Gespeichert. Sie können dieses Fenster schließen.', 'Salvo. Você pode fechar esta janela.', 'Tersimpan. Anda dapat menutup jendela ini.', 'تم الحفظ. يمكنك إغلاق هذه النافذة.'],
    'The learning system did not accept your progress. It is kept here; try again before you leave.': ['La plateforme de formation n’a pas accepté votre progression. Elle est conservée ici ; réessayez avant de quitter.', 'El sistema de aprendizaje no aceptó tu progreso. Se conserva aquí; inténtalo de nuevo antes de salir.', 'Das Lernsystem hat Ihren Fortschritt nicht angenommen. Er bleibt hier erhalten; versuchen Sie es erneut, bevor Sie gehen.', 'O sistema de aprendizagem não aceitou seu progresso. Ele está guardado aqui; tente novamente antes de sair.', 'Sistem pembelajaran tidak menerima kemajuan Anda. Kemajuan disimpan di sini; coba lagi sebelum keluar.', 'لم يقبل نظام التعلّم تقدّمك. إنه محفوظ هنا؛ حاول مرة أخرى قبل المغادرة.'],
    'This course cannot be opened. Its files are incomplete.': ['Ce cours ne peut pas être ouvert. Ses fichiers sont incomplets.', 'Este curso no se puede abrir. Sus archivos están incompletos.', 'Dieser Kurs kann nicht geöffnet werden. Seine Dateien sind unvollständig.', 'Este curso não pode ser aberto. Os arquivos estão incompletos.', 'Kursus ini tidak dapat dibuka. Berkasnya tidak lengkap.', 'لا يمكن فتح هذه الدورة. ملفاتها غير مكتملة.'],
    'This course was not started by a learning system that can track it. Start it again from there.': ['Ce cours n’a pas été lancé par une plateforme de formation capable de le suivre. Relancez-le depuis celle-ci.', 'Este curso no lo inició un sistema de aprendizaje que pueda registrarlo. Ábrelo de nuevo desde allí.', 'Dieser Kurs wurde nicht von einem Lernsystem gestartet, das ihn erfassen kann. Starten Sie ihn dort erneut.', 'Este curso não foi iniciado por um sistema de aprendizagem que possa acompanhá-lo. Inicie-o de novo a partir dele.', 'Kursus ini tidak dimulai dari sistem pembelajaran yang dapat melacaknya. Mulai lagi dari sana.', 'لم تُفتح هذه الدورة من نظام تعلّم يمكنه متابعتها. افتحها من هناك مرة أخرى.'],
    'Your saved progress could not be read.': ['Votre progression enregistrée n’a pas pu être lue.', 'No se pudo leer tu progreso guardado.', 'Ihr gespeicherter Fortschritt konnte nicht gelesen werden.', 'Não foi possível ler seu progresso salvo.', 'Kemajuan tersimpan Anda tidak dapat dibaca.', 'تعذّرت قراءة تقدّمك المحفوظ.'],
    'Your saved progress cannot be read. Starting again replaces it.': ['Votre progression enregistrée est illisible. Recommencer la remplace.', 'Tu progreso guardado no se puede leer. Si empiezas de nuevo, se reemplaza.', 'Ihr gespeicherter Fortschritt ist nicht lesbar. Ein Neubeginn ersetzt ihn.', 'Seu progresso salvo não pode ser lido. Começar de novo o substitui.', 'Kemajuan tersimpan Anda tidak dapat dibaca. Memulai lagi akan menggantinya.', 'لا يمكن قراءة تقدّمك المحفوظ. البدء من جديد يستبدله.'],
    'The learning system refused to start tracking. Your progress would not be recorded.': ['La plateforme de formation a refusé de démarrer le suivi. Votre progression ne serait pas enregistrée.', 'El sistema de aprendizaje rechazó iniciar el seguimiento. Tu progreso no se registraría.', 'Das Lernsystem hat die Erfassung nicht gestartet. Ihr Fortschritt würde nicht aufgezeichnet.', 'O sistema de aprendizagem recusou iniciar o acompanhamento. Seu progresso não seria registrado.', 'Sistem pembelajaran menolak memulai pelacakan. Kemajuan Anda tidak akan dicatat.', 'رفض نظام التعلّم بدء المتابعة. لن يُسجَّل تقدّمك.'],
    'No learning system was found. Your progress would not be recorded.': ['Aucune plateforme de formation n’a été trouvée. Votre progression ne serait pas enregistrée.', 'No se encontró ningún sistema de aprendizaje. Tu progreso no se registraría.', 'Es wurde kein Lernsystem gefunden. Ihr Fortschritt würde nicht aufgezeichnet.', 'Nenhum sistema de aprendizagem foi encontrado. Seu progresso não seria registrado.', 'Sistem pembelajaran tidak ditemukan. Kemajuan Anda tidak akan dicatat.', 'لم يُعثر على نظام تعلّم. لن يُسجَّل تقدّمك.'],
    'A browser cannot open this course from a folder. Put the files on a web server.': ['Un navigateur ne peut pas ouvrir ce cours depuis un dossier. Placez les fichiers sur un serveur web.', 'Un navegador no puede abrir este curso desde una carpeta. Pon los archivos en un servidor web.', 'Ein Browser kann diesen Kurs nicht aus einem Ordner öffnen. Legen Sie die Dateien auf einen Webserver.', 'Um navegador não pode abrir este curso a partir de uma pasta. Coloque os arquivos em um servidor web.', 'Peramban tidak dapat membuka kursus ini dari folder. Letakkan berkasnya di server web.', 'لا يمكن للمتصفح فتح هذه الدورة من مجلد. ضع الملفات على خادم ويب.'],
    'Your progress is kept in this browser.': ['Votre progression est conservée dans ce navigateur.', 'Tu progreso se guarda en este navegador.', 'Ihr Fortschritt wird in diesem Browser gespeichert.', 'Seu progresso fica guardado neste navegador.', 'Kemajuan Anda disimpan di peramban ini.', 'يُحفظ تقدّمك في هذا المتصفح.'],
    'This browser keeps no progress. It is lost when you close the page.': ['Ce navigateur ne conserve pas la progression. Elle est perdue à la fermeture de la page.', 'Este navegador no guarda el progreso. Se pierde al cerrar la página.', 'Dieser Browser speichert keinen Fortschritt. Er geht beim Schließen der Seite verloren.', 'Este navegador não guarda o progresso. Ele se perde ao fechar a página.', 'Peramban ini tidak menyimpan kemajuan. Kemajuan hilang saat halaman ditutup.', 'لا يحفظ هذا المتصفح التقدّم، وسيُفقد عند إغلاق الصفحة.'],
} satisfies Record<string, Row>;

export type Phrase = keyof typeof table;

let tag = 'en';
let column = -1;

/** Chooses the language, such as "fr-CA". One without translations is spoken in English. */
export function speak(language: string) {
    tag = language;
    column = languages.findIndex(known => known === language.toLowerCase().split('-')[0]);
}

/** The language in force, as it was asked for. */
export const spoken = () => tag;

export const directionOf = (language: string) =>
    /^(ar|ckb|dv|fa|he|ps|sd|ug|ur|yi)(-|$)/i.test(language) ? 'rtl' : 'ltr';

export function say(phrase: Phrase, ...values: (string | number)[]): string {
    const text = column < 0 ? phrase : table[phrase][column]!;
    return text.replace(/\{(\d)\}/g, (_, at: string) => String(values[Number(at)] ?? ''));
}

// A published page is marked with its language, so what is said before the course is read is in it too.
speak(document.documentElement.lang || 'en');
